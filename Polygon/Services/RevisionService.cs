using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;

namespace Polygon.Services;

internal record ProjectVersion(string Title, string Description, string? Website, string? TrailerUrl,
    string? HelpNeeded, Guid? HelpId, string? HelpUrl, ProjectStage Stage, DateTime? CompletedAt, bool CoverChanged)
{
    internal static ProjectVersion Capture(Project p, bool coverChanged = false) =>
        new(p.Title, p.Description, p.Website, p.TrailerUrl, p.HelpNeeded, p.HelpId, p.HelpUrl, p.Stage, p.CompletedAt, coverChanged);

    internal void Restore(Project p, byte[]? cover)
    {
        p.Title = Title;
        p.Description = Description;
        p.Website = Website;
        p.TrailerUrl = TrailerUrl;
        p.HelpNeeded = HelpNeeded;
        p.HelpId = HelpId;
        p.HelpUrl = HelpUrl;
        p.Stage = Stage;
        p.CompletedAt = CompletedAt;
        if (CoverChanged) p.Cover = cover;
        p.UpdatedAt = DateTime.UtcNow;
    }
}

internal record PostVersion(string Body, string? Headline, string? Link, DateTime CreatedAt,
    ProjectStage Stage, Guid? FeedbackId, bool ReopenClaim);
internal record TaskVersion(TaskPriority Priority, Guid? AssigneeId, DateTime? SubmittedAt,
    Guid? SubmittedById, DateTime? CompletedAt);
internal record InterestVersion(bool Value, DateTime? SupportedAt);

internal static class Revisions
{
    internal static void Remember<T>(this AppDbContext db, AdminEvent entry, string group, Guid subject,
        T before, byte[]? image = null, Guid? profile = null) =>
        db.Revisions.Add(new ContentRevision
        {
            EventId = entry.Id, ProjectId = entry.ProjectId, ProfileId = profile, SubjectId = subject,
            Group = group, Payload = JsonSerializer.Serialize(before), Image = image
        });

    // The same condition is used by the list and again after locking the resource.
    internal static IQueryable<ContentRevision> Available(this AppDbContext db) =>
        db.Revisions.Where(r => r.Payload != null &&
            (r.Group != "invite" || db.Teams.Any(t => t.Id == r.SubjectId)) &&
            (r.Group != "team" || db.Teams.Any(t => t.Id == r.SubjectId && t.OwnerId == r.ProfileId &&
                !t.Members.Any(m => m.ProfileId != t.OwnerId) && !db.Projects.Any(p => p.TeamId == t.Id))) &&
            !db.Revisions.Any(next =>
            next.ProjectId == r.ProjectId && next.ProfileId == r.ProfileId && next.SubjectId == r.SubjectId && next.Group == r.Group &&
            next.Position > r.Position && next.Payload != null));
}

public sealed partial class AdminService
{
    public async Task UndoRevisionAsync(Guid eventId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var actor = await AuthorizeAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var e = await db.ContentEvents.SingleOrDefaultAsync(x => x.Id == eventId) ?? throw new ContentChangedException();
        var key = await db.Revisions.Where(r => r.EventId == eventId)
            .Select(r => new { r.Group, r.SubjectId }).SingleOrDefaultAsync() ?? throw new ContentChangedException();
        var id = key.SubjectId;
        if (key.Group is "team" or "invite")
            await TeamService.LockAsync(db, id);
        else if (key.Group == "task")
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM tasks WHERE id = {id} FOR UPDATE");
        else if (e.ProjectId is Guid projectId)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {projectId} FOR UPDATE");
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM profiles WHERE id = {id} FOR UPDATE");

        var r = await db.Available().SingleOrDefaultAsync(x => x.EventId == eventId)
            ?? throw new ContentChangedException();
        T Read<T>() => JsonSerializer.Deserialize<T>(r.Payload!) ?? throw new ContentChangedException();
        switch (r.Group)
        {
            case "claim":
                await RewardService.ReopenRejectedAsync(db, id);
                break;
            case "team":
                var team = await db.Teams.SingleAsync(t => t.Id == id);
                if (team.OwnerId != r.ProfileId || await db.TeamMembers.AnyAsync(m => m.TeamId == id && m.ProfileId != team.OwnerId)
                    || await db.Projects.AnyAsync(p => p.TeamId == id))
                    throw new ValidationException("Команда уже используется. Сначала проверьте участников и проекты.");
                db.Teams.Remove(team);
                break;
            case "invite":
                await UndoInvitationAsync(db, e, id, r.ProfileId!.Value, Read<Guid[]>());
                break;
            case "project":
                Read<ProjectVersion>().Restore(await db.Projects.SingleAsync(p => p.Id == id), r.Image);
                break;
            case "post":
                await RestorePostAsync(db, e, r);
                break;
            case "task":
                var task = await db.Tasks.SingleOrDefaultAsync(t => t.Id == id && t.ProjectId == r.ProjectId)
                    ?? throw new ContentChangedException();
                if (e.Action == nameof(ActivityKind.TaskAdded))
                {
                    if (await db.RewardClaims.AnyAsync(c => c.SourceId == id) || await db.PointEvents.AnyAsync(p => p.TaskId == id))
                        throw new ValidationException("Задача связана с наградой. Удаление недоступно.");
                    db.Tasks.Remove(task);
                    break;
                }
                var previous = Read<TaskVersion>();
                if (previous.AssigneeId is Guid person && !await db.ProjectMembers.AnyAsync(m =>
                        m.ProjectId == r.ProjectId && m.ProfileId == person))
                    throw new ValidationException("Прежний исполнитель больше не состоит в проекте.");
                task.Priority = previous.Priority;
                task.AssigneeId = previous.AssigneeId;
                task.SubmittedAt = previous.SubmittedAt;
                task.SubmittedById = previous.SubmittedById;
                task.CompletedAt = previous.CompletedAt;
                break;
            case "follow":
            case "support":
                var interest = await db.Interests.SingleOrDefaultAsync(i => i.ProjectId == r.ProjectId && i.ProfileId == id)
                    ?? throw new ContentChangedException();
                var value = Read<InterestVersion>();
                if (r.Group == "follow")
                {
                    if (value.Value && await db.Projects.AnyAsync(p => p.Id == r.ProjectId &&
                        (p.OwnerId == id || p.Members.Any(m => m.ProfileId == id))))
                        throw new ValidationException("Участник не может подписаться на свой проект.");
                    interest.Following = value.Value;
                }
                else
                {
                    interest.Supported = value.Value;
                    interest.SupportedAt = value.SupportedAt;
                }
                break;
            case "name":
            case "avatar":
                var profile = await db.Profiles.SingleAsync(p => p.Id == id);
                if (r.Group == "name") profile.DisplayName = Read<string>();
                else profile.Avatar = r.Image;
                break;
            default: throw new ContentChangedException();
        }
        r.Payload = null;
        r.Image = null;
        db.Record(actor, e.TargetId, ActivityKind.RevisionUndone, e.ProjectId, ActivityJournal.Caption(e.Action));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static async Task UndoInvitationAsync(AppDbContext db, AdminEvent e, Guid teamId, Guid person, Guid[] projects)
    {
        var member = await db.TeamMembers.SingleOrDefaultAsync(m => m.TeamId == teamId && m.ProfileId == person);
        switch (e.Action)
        {
            case nameof(ActivityKind.InvitationSent) when member is { Accepted: false }:
                db.TeamMembers.Remove(member);
                break;
            case nameof(ActivityKind.InvitationDeclined) when member == null:
                db.TeamMembers.Add(new TeamMember { TeamId = teamId, ProfileId = person });
                break;
            case nameof(ActivityKind.InvitationAccepted) when member is { Accepted: true }:
                if (await db.Teams.AnyAsync(t => t.Id == teamId && t.OwnerId == person) ||
                    await db.Tasks.AnyAsync(t => projects.Contains(t.ProjectId) && t.AssigneeId == person))
                    throw new ValidationException("Передайте управление командой и назначенные задачи.");
                if (await db.ProjectMembers.Where(m => projects.Contains(m.ProjectId) && m.ProfileId == person)
                        .ExecuteDeleteAsync() != projects.Length)
                    throw new ContentChangedException();
                member.Accepted = false;
                break;
            default: throw new ContentChangedException();
        }
    }

    private static async Task RestorePostAsync(AppDbContext db, AdminEvent e, ContentRevision revision)
    {
        var post = await db.Updates.SingleOrDefaultAsync(u => u.Id == e.TargetId && u.ProjectId == e.ProjectId);
        if (e.Action == nameof(ActivityKind.PostAdded))
        {
            if (post == null) throw new ContentChangedException();
            await RewardService.WithdrawUpdateAsync(db, post.Id);
            db.Updates.Remove(post);
            return;
        }
        var previous = JsonSerializer.Deserialize<PostVersion>(revision.Payload!) ?? throw new ContentChangedException();
        if (e.Action == nameof(ActivityKind.PostDeleted))
        {
            if (post != null || revision.ProfileId is not Guid author || e.ProjectId is not Guid project)
                throw new ContentChangedException();
            post = new ProjectUpdate
            {
                Id = e.TargetId, ProjectId = project, AuthorId = author,
                CreatedAt = previous.CreatedAt, Stage = previous.Stage,
                FeedbackId = previous.FeedbackId is Guid feedback &&
                    await db.Feedbacks.AnyAsync(f => f.Id == feedback && f.ProjectId == project) ? feedback : null
            };
            db.Updates.Add(post);
            if (previous.ReopenClaim) await RewardService.ReopenUpdateAsync(db, post.Id);
        }
        if (post == null) throw new ContentChangedException();
        post.Body = previous.Body;
        post.Headline = previous.Headline;
        post.Link = previous.Link;
    }
}
