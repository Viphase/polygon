using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services.Projects;
using System.ComponentModel.DataAnnotations;

namespace Polygon.Services;

public sealed class ContentChangedException : InvalidOperationException;

public enum AdminAction
{
    Block, Unblock, DeleteAccount, RestoreAccount,
    HideProject, RestoreProject, HideComment, RestoreComment, EditProject, GrantAdmin,
    PurgeProject, PurgeComment, PurgeAccount, RestoreTeam, UndoRevision, WithdrawSubmission
}

public record AccountRow(Guid Id, string Login, string Name, bool Blocked, bool Deleted, bool Admin, bool Self);
public record ContentRow(Guid Id, Guid ProjectId, string Title, string Body, bool Hidden, bool ParentHidden,
    Guid AuthorId, string Author, string? Login = null);
public record AdminSummary(int Users, int Blocked, int Deleted, int Projects, int HiddenProjects, int Comments, int HiddenComments);
public record AuditRow(AdminEvent Entry, string Actor, string Target, AdminAction? Undo,
    RewardKind? RewardUndo, string State);

public sealed partial class AdminService(CurrentAccountService current, IServiceScopeFactory scopes,
    IDbContextFactory<AppDbContext> factory)
{
    public const int PageSize = 20;

    private static IQueryable<Guid> AdminIds(AuthDbContext db) =>
        from assignment in db.UserRoles
        join role in db.Roles on assignment.RoleId equals role.Id
        where role.Name == AuthRoleSeeder.AdministratorRole
        select assignment.UserId;

    private async Task<Guid> AuthorizeAsync(AuthDbContext db)
    {
        var actor = await current.RequireUserIdAsync();
        if (!await AdminIds(db).ContainsAsync(actor)) throw new UnauthorizedAccessException();
        return actor;
    }

    public async Task RequireAdminAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        await AuthorizeAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
    }

    public async Task<AdminSummary> SummaryAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await AuthorizeAsync(auth);
        await using var db = await factory.CreateDbContextAsync();
        return new(await auth.Users.CountAsync(), await auth.Users.CountAsync(u => u.IsBlocked),
            await auth.Users.CountAsync(u => u.IsDeleted), await db.Projects.CountAsync(),
            await db.Projects.CountAsync(p => p.IsHidden), await db.Feedbacks.CountAsync(),
            await db.Feedbacks.CountAsync(f => f.IsHidden));
    }

    public async Task<List<AccountRow>> AccountsAsync(string search, int page, Guid? id = null, int limit = PageSize)
    {
        await using var scope = scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var actor = await AuthorizeAsync(auth);
        await using var db = await factory.CreateDbContextAsync();
        var query = auth.Users.AsNoTracking();
        if (id.HasValue) query = query.Where(u => u.Id == id);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            // PostgreSQL's C locale only lowercases ASCII. Fold Cyrillic explicitly.
            var matches = await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM profiles
                WHERE strpos(lower(translate(display_name,
                    'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ',
                    'абвгдеёжзийклмнопрстуфхцчшщъыьэюя')), {term}) > 0
                """).ToListAsync();
            query = query.Where(u => matches.Contains(u.Id) || u.UserName!.ToLower().Contains(term));
        }
        var admins = AdminIds(auth);
        var users = await query.OrderBy(u => u.UserName).ThenBy(u => u.Id)
            .Skip(page * PageSize).Take(limit + 1)
            .Select(u => new { u.Id, u.UserName, u.IsBlocked, u.IsDeleted, Admin = admins.Contains(u.Id) })
            .ToListAsync();
        var ids = users.Select(u => u.Id).ToArray();
        var names = await db.Profiles.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName);
        return users.Select(u => new AccountRow(u.Id, u.UserName ?? "", names.GetValueOrDefault(u.Id, "Без профиля"),
            u.IsBlocked, u.IsDeleted, u.Admin, u.Id == actor)).ToList();
    }

    public async Task<List<ContentRow>> ContentAsync(bool comments, int page, int limit = PageSize)
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var rows = comments
            ? await db.Feedbacks.OrderByDescending(f => f.CreatedAt).ThenBy(f => f.Id)
                .Skip(page * PageSize).Take(limit + 1)
                .Select(f => new ContentRow(f.Id, f.ProjectId, f.Project.Title,
                    f.Body, f.IsHidden, f.Project.IsHidden, f.AuthorId, f.Author.DisplayName, null)).ToListAsync()
            : await db.Projects.Where(p => !db.RewardClaims.Any(c => c.ProjectId == p.Id &&
                c.Kind == RewardKind.Moderation && c.Status != RewardStatus.Granted)).OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
                .Skip(page * PageSize).Take(limit + 1)
                .Select(p => new ContentRow(p.Id, p.Id, p.Title, "", p.IsHidden, false, p.OwnerId, p.Owner.DisplayName, null)).ToListAsync();
        await using var scope = scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var ids = rows.Select(r => r.AuthorId).Distinct().ToArray();
        var logins = await auth.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName);
        return rows.Select(r => r with { Login = logins.GetValueOrDefault(r.AuthorId) }).ToList();
    }

    public async Task<List<AuditRow>> HistoryAsync(int page, int limit = PageSize)
    {
        await using var scope = scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var viewer = await AuthorizeAsync(auth);
        await using var db = await factory.CreateDbContextAsync();
        Task<List<AdminEvent>> Recent(DbSet<AdminEvent> events) => events.AsNoTracking()
            .OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).Take(page * PageSize + limit + 1).ToListAsync();
        var recent = (await Recent(auth.AccountEvents)).Concat(await Recent(db.ContentEvents))
            .OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).ToList();
        var entries = recent.Skip(page * PageSize).Take(limit + 1).ToList();
        var targets = entries.Select(e => e.ProjectId ?? e.TargetId).Distinct().ToArray();
        var ids = entries.Select(e => e.ActorId).Concat(targets.Select(id => (Guid?)id)).ToArray();
        var names = await auth.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName);
        var titles = await db.Projects.Where(p => targets.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Title);
        var comments = await db.Feedbacks.Where(f => targets.Contains(f.Id))
            .Select(f => new { f.Id, Text = f.Body.Substring(0, 70) })
            .ToDictionaryAsync(f => f.Id, f => f.Text);
        string Target(Guid id) => names.GetValueOrDefault(id) is string login ? "@" + login
            : titles.GetValueOrDefault(id) ?? comments.GetValueOrDefault(id) ?? id.ToString();
        var registrations = entries.Where(e => e.Action == nameof(ActivityKind.AccountCreated) && e.TargetId != viewer)
            .Select(e => e.TargetId).ToArray();
        var active = await auth.Users.Where(u => registrations.Contains(u.Id) && !u.IsDeleted &&
            !AdminIds(auth).Contains(u.Id) && !auth.AccountEvents.Any(a => a.TargetId == u.Id &&
                ModerationActions.Contains(a.Action))).Select(u => u.Id).ToHashSetAsync();
        var submissions = entries.Where(e => e.Action == nameof(ActivityKind.ProjectSubmitted)).Select(e => e.TargetId).ToArray();
        var pending = await db.RewardClaims.Where(c => submissions.Contains(c.ProjectId) &&
            c.Kind == RewardKind.Moderation && c.Status == RewardStatus.Pending).Select(c => c.ProjectId).ToHashSetAsync();
        var eventIds = entries.Select(e => e.Id).ToArray();
        var versions = await db.Revisions.Where(r => eventIds.Contains(r.EventId))
            .Select(r => new { r.EventId, Used = r.Payload == null })
            .ToDictionaryAsync(r => r.EventId, r => r.Used);
        var available = await db.Available().Where(r => eventIds.Contains(r.EventId))
            .Select(r => r.EventId).ToHashSetAsync();
        var deleted = entries.Where(e => e.Action == nameof(ActivityKind.TeamDeleted)).Select(e => e.Id).ToArray();
        var recoverable = await db.TeamRecoveries.Where(r => deleted.Contains(r.Id)).Select(r => r.Id).ToHashSetAsync();
        var ledgerIds = entries.Where(e => e.Action is nameof(ActivityKind.BalanceChanged)
                or nameof(ActivityKind.RewardGranted) or nameof(ActivityKind.Freeze) or nameof(ActivityKind.Unfreeze))
            .Select(e => e.Id).ToArray();
        var operations = await db.RewardEntries.Where(e => ledgerIds.Contains(e.Id)
                && db.Profiles.Any(p => p.Id == e.ProfileId))
            .Select(e => new { e.Id, e.ProfileId, e.Kind,
                Reversed = db.RewardEntries.Any(r => r.ReversesId == e.Id) })
            .ToDictionaryAsync(e => e.Id);
        var freezes = recent.Where(e => e.Action is nameof(ActivityKind.Freeze) or nameof(ActivityKind.Unfreeze))
            .DistinctBy(e => e.TargetId).Select(e => e.Id).ToHashSet();
        RewardKind? RewardUndo(AdminEvent e)
        {
            if (!operations.TryGetValue(e.Id, out var op) || op.ProfileId != e.TargetId || op.Reversed) return null;
            return op.Kind switch
            {
                RewardKind.Freeze => freezes.Contains(e.Id) ? RewardKind.Unfreeze : null,
                RewardKind.Unfreeze => freezes.Contains(e.Id) ? RewardKind.Freeze : null,
                _ => RewardKind.Reversal
            };
        }
        var restoredTeams = recent.Where(e => e.Action == nameof(ActivityKind.TeamRestored))
            .Select(e => e.TargetId).ToHashSet();
        var latest = recent.Where(e => ModerationActions.Contains(e.Action))
            .DistinctBy(e => e.TargetId).Select(e => e.Id).ToHashSet();
        return entries.Select(e => new AuditRow(e, e.ActorId is Guid actor
            ? names.GetValueOrDefault(actor) ?? "Удалённый аккаунт"
            : e.Action == nameof(AdminAction.GrantAdmin) ? "Консоль сервера" : "Система",
            e.ProjectId.HasValue || e.Detail == null || names.ContainsKey(e.TargetId)
                ? Target(e.ProjectId ?? e.TargetId) : "",
            e.Action == nameof(ActivityKind.AccountCreated) && active.Contains(e.TargetId) ? AdminAction.DeleteAccount :
            e.Action == nameof(ActivityKind.ProjectSubmitted) && pending.Contains(e.TargetId) ? AdminAction.WithdrawSubmission :
            available.Contains(e.Id) ? AdminAction.UndoRevision :
            recoverable.Contains(e.Id) ? AdminAction.RestoreTeam : latest.Contains(e.Id) ? Inverse(e.Action) : null, RewardUndo(e),
            versions.TryGetValue(e.Id, out var used) ? used ? "Уже отменено" :
                e.Action == nameof(ActivityKind.TeamCreated) ? "Состав изменился" : "Сначала отмените новую правку" :
            e.Action is nameof(ActivityKind.PostDeleted) or nameof(ActivityKind.PostEdited)
                or nameof(ActivityKind.ProjectEdited) or nameof(AdminAction.EditProject) ? "Нет старой версии" :
            e.Action == nameof(ActivityKind.TeamDeleted) && restoredTeams.Contains(e.TargetId) ? "Восстановлена" :
            operations.GetValueOrDefault(e.Id)?.Reversed == true ? "Уже отменено" :
            Inverse(e.Action) != null || operations.ContainsKey(e.Id) ? "Есть более новое действие" :
            "Без отмены")).ToList();
    }

    private static readonly string[] ModerationActions = [..Enum.GetNames<AdminAction>().Where(a => a != nameof(AdminAction.EditProject)),
        nameof(ActivityKind.CommentAdded), nameof(ActivityKind.HelpResponse), nameof(ActivityKind.ProjectPublished)];

    private static AdminAction? Inverse(string action) => action switch
    {
        nameof(AdminAction.Block) => AdminAction.Unblock,
        nameof(AdminAction.Unblock) => AdminAction.Block,
        nameof(AdminAction.DeleteAccount) => AdminAction.RestoreAccount,
        nameof(AdminAction.RestoreAccount) => AdminAction.DeleteAccount,
        nameof(AdminAction.HideProject) => AdminAction.RestoreProject,
        nameof(ActivityKind.ProjectPublished) or nameof(AdminAction.RestoreProject) => AdminAction.HideProject,
        nameof(AdminAction.HideComment) => AdminAction.RestoreComment,
        nameof(ActivityKind.CommentAdded) or nameof(ActivityKind.HelpResponse) or nameof(AdminAction.RestoreComment) => AdminAction.HideComment,
        _ => null
    };

    private static async Task CheckUndoAsync(DbSet<AdminEvent> events, Guid target, Guid expected, AdminAction action)
    {
        var last = await events.Where(e => e.TargetId == target && ModerationActions.Contains(e.Action))
            .OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).FirstOrDefaultAsync();
        if (last == null || last.Id != expected || Inverse(last.Action) != action)
            throw new ContentChangedException();
    }

    public async Task ChangeAccountAsync(Guid id, AdminAction action, Guid? undo = null)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Serialize account decisions before rechecking the actor, including across app instances.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71809421)");
        var actor = await AuthorizeAsync(db);
        if (undo.HasValue)
        {
            if (action == AdminAction.DeleteAccount && !await db.AccountEvents.AnyAsync(e =>
                    e.TargetId == id && ModerationActions.Contains(e.Action)))
            {
                await using var content = await factory.CreateDbContextAsync();
                if (await AdminIds(db).ContainsAsync(id) || !await content.ContentEvents.AnyAsync(e =>
                        e.Id == undo.Value && e.TargetId == id && e.Action == nameof(ActivityKind.AccountCreated)))
                    throw new ContentChangedException();
            }
            else await CheckUndoAsync(db.AccountEvents, id, undo.Value, action);
        }
        if (id == actor) throw new UnauthorizedAccessException();
        var target = await db.Users.SingleOrDefaultAsync(u => u.Id == id) ?? throw new ContentChangedException();
        var admins = AdminIds(db);
        if (action is AdminAction.Block or AdminAction.DeleteAccount or AdminAction.PurgeAccount && await admins.ContainsAsync(id)
            && !await db.Users.AnyAsync(u => admins.Contains(u.Id) && u.Id != id && !u.IsBlocked && !u.IsDeleted))
            throw new UnauthorizedAccessException();

        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (action == AdminAction.PurgeAccount)
        {
            if (!target.IsDeleted) throw new ContentChangedException();
            // Stage Identity deletion and audit together. A failure in Main rolls both back.
            db.AccountEvents.Add(Entry(actor, id, action));
            if (!(await manager.DeleteAsync(target)).Succeeded) throw new ContentChangedException();
            await RemoveProfileAsync(id);
            await transaction.CommitAsync();
            return;
        }

        switch (action)
        {
            case AdminAction.Block when !target.IsBlocked && !target.IsDeleted: target.IsBlocked = true; break;
            case AdminAction.Unblock when target.IsBlocked && !target.IsDeleted: target.IsBlocked = false; break;
            case AdminAction.DeleteAccount when !target.IsDeleted: target.IsDeleted = true; break;
            case AdminAction.RestoreAccount when target.IsDeleted:
                // If the final Auth commit failed after Main committed, only retry purge.
                await using (var main = await factory.CreateDbContextAsync())
                {
                    if (!await main.Profiles.AnyAsync(p => p.Id == id))
                        throw new ValidationException("Профиль отсутствует. Восстановление невозможно.");
                }
                target.IsDeleted = false;
                break;
            default: throw new InvalidOperationException();
        }
        db.AccountEvents.Add(Entry(actor, id, action));
        if (!(await manager.UpdateSecurityStampAsync(target)).Succeeded) throw new InvalidOperationException();
        await transaction.CommitAsync();
    }

    private async Task RemoveProfileAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var profile = await db.Profiles.SingleOrDefaultAsync(p => p.Id == id);
        if (profile is null) return; // Safe retry after a partial commit across databases.

        // Preserve shared work under a fresh, non-login identity without personal fields.
        if (await db.Projects.AnyAsync(p => p.OwnerId == id) ||
            await db.Updates.AnyAsync(u => u.AuthorId == id) ||
            await db.Feedbacks.AnyAsync(f => f.AuthorId == id) ||
            await db.Reports.AnyAsync(r => r.ReporterId == id))
        {
            var author = new Profile { DisplayName = "Удалённый пользователь" };
            db.Profiles.Add(author);
            await db.SaveChangesAsync();
            await db.Projects.Where(p => p.OwnerId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.OwnerId, author.Id));
            await db.Updates.Where(u => u.AuthorId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.AuthorId, author.Id));
            await db.Feedbacks.Where(f => f.AuthorId == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.AuthorId, author.Id));
            await db.Reports.Where(r => r.ReporterId == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ReporterId, author.Id));
        }
        await db.Reports.Where(r => r.ModeratorId == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ModeratorId, (Guid?)null));
        await db.Tasks.Where(t => t.AssigneeId == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssigneeId, (Guid?)null));
        await db.ProjectMembers.Where(m => m.ProfileId == id).ExecuteDeleteAsync();
        await db.Reminders.Where(r => r.RecipientId == id).ExecuteDeleteAsync();
        await db.ProfileCosmetics.Where(c => c.ProfileId == id).ExecuteDeleteAsync();
        await db.PointEvents.Where(e => e.ProfileId == id).ExecuteDeleteAsync();
        await db.Interests.Where(i => i.ProfileId == id).ExecuteDeleteAsync();
        // A surviving member takes over invitations when the team creator is purged.
        var owned = await db.Teams.Where(t => t.OwnerId == id).OrderBy(t => t.Id).ToListAsync();
        foreach (var team in owned)
        {
            await TeamService.LockAsync(db, team.Id);
            team.OwnerId = await db.TeamMembers.Where(m => m.TeamId == team.Id && m.Accepted && m.ProfileId != id)
                .OrderBy(m => m.ProfileId).Select(m => (Guid?)m.ProfileId).FirstOrDefaultAsync();
            if (team.OwnerId == null)
                await db.TeamMembers.Where(m => m.TeamId == team.Id && !m.Accepted).ExecuteDeleteAsync();
        }
        db.Profiles.Remove(profile);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static AdminEvent Entry(Guid actor, Guid id, AdminAction action) =>
        new() { ActorId = actor, TargetId = id, Action = action.ToString() };

    public async Task RestoreTeamAsync(Guid eventId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var actor = await AuthorizeAsync(auth);
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var deletion = await db.ContentEvents.SingleOrDefaultAsync(e => e.Id == eventId &&
            e.Action == nameof(ActivityKind.TeamDeleted));
        var data = await db.TeamRecoveries.SingleOrDefaultAsync(r => r.Id == eventId);
        if (deletion?.ActorId is not Guid owner || deletion.Detail == null || data == null ||
            !data.Members.Contains(owner) ||
            await db.TeamRecoveries.Where(r => r.Id == eventId).ExecuteDeleteAsync() != 1)
            throw new ContentChangedException();

        var people = data.Members.Concat(data.Invitations).ToArray();
        if (await auth.Users.CountAsync(u => people.Contains(u.Id) && !u.IsDeleted) != people.Length ||
            await db.Profiles.CountAsync(p => people.Contains(p.Id)) != people.Length)
            throw new ValidationException("Часть участников или приглашённых больше недоступна.");

        var id = deletion.TargetId;
        db.Teams.Add(new Team
        {
            Id = id, OwnerId = owner, Name = deletion.Detail,
            Members = people.Select(person => new TeamMember
                { ProfileId = person, Accepted = data.Members.Contains(person) }).ToList()
        });
        db.Record(actor, id, ActivityKind.TeamRestored, detail: deletion.Detail);
        await db.SaveChangesAsync();
        if (await db.Projects.Where(p => data.Projects.Contains(p.Id) && p.TeamId == null)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.TeamId, id)) != data.Projects.Length)
            throw new ValidationException("Один из проектов удалён или уже связан с другой командой.");
        await tx.CommitAsync();
    }

    public async Task ChangeContentAsync(Guid id, AdminAction action, Guid? undo = null)
    {
        await using var scope = scopes.CreateAsyncScope();
        var actor = await AuthorizeAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        if (undo.HasValue)
        {
            if (action is AdminAction.HideComment or AdminAction.RestoreComment)
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM feedback WHERE id = {id} FOR UPDATE");
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {id} FOR UPDATE");
            await CheckUndoAsync(db.ContentEvents, id, undo.Value, action);
        }
        var hide = action is AdminAction.HideProject or AdminAction.HideComment;
        var changed = action switch
        {
            AdminAction.PurgeProject => await PurgeProjectAsync(db, id),
            AdminAction.PurgeComment => await PurgeCommentAsync(db, id),
            AdminAction.HideProject or AdminAction.RestoreProject => await db.Projects
                .Where(p => p.Id == id && p.IsHidden != hide && !db.RewardClaims.Any(c =>
                    c.ProjectId == id && c.Kind == RewardKind.Moderation && c.Status != RewardStatus.Granted)).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsHidden, hide)),
            AdminAction.HideComment or AdminAction.RestoreComment => await db.Feedbacks
                .Where(f => f.Id == id && f.IsHidden != hide).ExecuteUpdateAsync(s => s.SetProperty(f => f.IsHidden, hide)),
            _ => throw new InvalidOperationException()
        };
        if (changed != 1) throw new ContentChangedException();
        db.ContentEvents.Add(Entry(actor, id, action));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // Called inside ChangeContentAsync's transaction. Lock before touching dependents
    // so a concurrent restore cannot turn a public record into a purge target.
    private static async Task<int> PurgeCommentAsync(AppDbContext db, Guid id)
    {
        var locked = await db.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM feedback WHERE id = {id} AND is_hidden FOR UPDATE
            """).SingleOrDefaultAsync();
        if (locked is null) throw new ContentChangedException();
        await db.Reports.Where(r => r.FeedbackId == id).ExecuteDeleteAsync();
        return await db.Feedbacks.Where(f => f.Id == id && f.IsHidden).ExecuteDeleteAsync();
    }

    private static async Task<int> PurgeProjectAsync(AppDbContext db, Guid id)
    {
        var locked = await db.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM projects WHERE id = {id} AND is_hidden FOR UPDATE
            """).SingleOrDefaultAsync();
        if (locked is null) throw new ContentChangedException();
        await db.Reports.Where(r => r.ProjectId == id || r.Feedback!.ProjectId == id).ExecuteDeleteAsync();

        // Keep the profile's earned points even when the original task is gone.
        await db.PointEvents.Where(e => e.Task!.ProjectId == id).ExecuteUpdateAsync(s => s
            .SetProperty(e => e.TaskId, (Guid?)null)
            .SetProperty(e => e.EventType, PointEventType.ArchivedTaskReward));
        // Assigned tasks reference memberships with ON DELETE RESTRICT.
        await db.Tasks.Where(t => t.ProjectId == id).ExecuteDeleteAsync();
        return await db.Projects.Where(p => p.Id == id && p.IsHidden).ExecuteDeleteAsync();
    }

    public async Task<CreateProjectInput> ReadProjectAsync(Guid id)
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.Projects.Where(p => p.Id == id).Select(p => new CreateProjectInput
        {
            Title = p.Title, Description = p.Description, Stage = p.Stage, HelpNeeded = p.HelpNeeded, Website = p.Website,
            HelpId = p.HelpId, HelpUrl = p.HelpUrl, TrailerUrl = p.TrailerUrl
        }).SingleAsync();
    }

    public async Task EditProjectAsync(Guid id, CreateProjectInput input)
    {
        await using var scope = scopes.CreateAsyncScope();
        var actor = await AuthorizeAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        Validator.ValidateObject(input, new ValidationContext(input), true);
        var site = string.IsNullOrWhiteSpace(input.Website) ? null : input.Website.Trim();
        if (input.Title.Trim().Length < 3 || !Enum.IsDefined(input.Stage) ||
            site != null && (site.Length > 2048 || !Uri.TryCreate(site, UriKind.Absolute, out var uri) || uri.Scheme != "https"))
            throw new ValidationException("Проверьте название, этап и ссылку HTTPS.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {id} FOR UPDATE");
        var project = await db.Projects.SingleAsync(p => p.Id == id);
        var before = ProjectVersion.Capture(project);
        project.Title = input.Title.Trim();
        project.Description = input.Description.Trim();
        if (project.HelpId != input.HelpId)
            throw new ValidationException("Запрос изменился. Откройте редактор заново.");
        project.TrailerUrl = ProjectText.Optional(input.TrailerUrl);
        project.SetHelp(input.HelpNeeded, input.HelpUrl);
        project.Website = site;
        project.Stage = input.Stage;
        project.UpdatedAt = DateTime.UtcNow;
        project.CompletedAt = input.Stage == ProjectStage.Completed ? project.CompletedAt ?? project.UpdatedAt : null;
        var entry = Entry(actor, id, AdminAction.EditProject);
        entry.ProjectId = id;
        db.ContentEvents.Add(entry);
        db.Remember(entry, "project", id, before);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
