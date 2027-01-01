using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Services.Projects;
using Polygon.Data;

namespace Polygon.Services;

public sealed record ProjectFeedItem
{
    public Guid? HelpId { get; init; }
    public string? HelpUrl { get; init; }
    public string? TrailerUrl { get; init; }
    public int TaskCount { get; init; }
    public int CompletedTasks { get; init; }
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required ProjectStage Stage { get; init; }
    public string? OwnerFrame { get; init; }
    public string? CardSkin { get; init; }
    public string? TaskSkin { get; init; }
    public long OwnerExperience { get; init; }
    public Guid? CaptainId { get; init; }
    public bool CanConfirm { get; init; }
    public bool IsOwner { get; init; }
    public required Guid OwnerId { get; init; }
    public string? TeamName { get; init; }
    public required string OwnerName { get; init; }
    public required string? HelpNeeded { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }
    public required string? LatestNews { get; init; }
    public required bool HasCover { get; init; }
    public required string? Website { get; init; }
    public required int FeedbackCount { get; init; }
    public required int SupportCount { get; init; }
    public required bool Supported { get; init; }
    public required bool Following { get; init; }
    public required bool CanEdit { get; init; }
}

public sealed record ProjectMessage(Guid AuthorId, string Author, string Body, DateTime CreatedAt, Guid Id,
    Guid? HelpId, string? HelpTopic, long Experience, RewardKind? Mark, string? Frame = null);

public sealed record BlogPost(Guid Id, Guid AuthorId, string Author, string Body, DateTime CreatedAt,
    ProjectStage Stage, string? Headline, string? Link, Guid? FeedbackId, bool IsAuthor);

public sealed record PublicProfileDto(string DisplayName, bool HasAvatar, List<ProjectFeedItem> Projects, bool HasMore, long Experience, long? Vertices, string? Frame = null);

public sealed record ProjectDetailsDto(
    ProjectFeedItem Project, List<TeamPerson> Members, List<TaskInfo> Tasks, bool SignedIn,
    List<BlogPost> Updates, List<ProjectMessage> Comments, List<ProjectMessage> Responses);

public sealed class ProjectService(
    IDbContextFactory<AppDbContext> dbFactory, CurrentAccountService account, ExperienceChanges experience)
{
    private static IQueryable<ProjectFeedItem> Cards(AppDbContext db, Guid? viewer, Guid? profileId = null,
        string? searchText = null, bool includeNews = false, bool full = false)
    {
        var projects = db.Projects.AsNoTracking().Where(p => !p.IsHidden);
        if (profileId is Guid id)
            projects = projects.Where(p => p.OwnerId == id || p.Members.Any(m => m.ProfileId == id));

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            string pattern = $"%{searchText.Trim()}%";
            projects = projects.Where(p => EF.Functions.ILike(p.Title, pattern)
                || EF.Functions.ILike(p.Description, pattern)
                || EF.Functions.ILike(p.Owner.DisplayName, pattern)
                || (p.Team != null && EF.Functions.ILike(p.Team.Name, pattern))
                || (p.HelpNeeded != null && EF.Functions.ILike(p.HelpNeeded, pattern)));
        }

        return projects
            .Select(p => new ProjectFeedItem
            {
                Id = p.Id,
                Title = p.Title,
                Description = full ? p.Description : p.Description.Substring(0, 240),
                Stage = p.Stage,
                OwnerId = p.OwnerId,
                CaptainId = p.Team == null ? p.OwnerId : p.Team.OwnerId,
                CanConfirm = viewer != null && (p.Team == null ? p.OwnerId : p.Team.OwnerId) == viewer,
                IsOwner = p.OwnerId == viewer,
                OwnerExperience = p.Owner.Experience,
                OwnerFrame = p.Owner.AvatarFrame, CardSkin = p.CardSkin, TaskSkin = p.TaskSkin,
                OwnerName = p.Owner.DisplayName,
                TeamName = p.Team == null ? null : p.Team.Name,
                HelpNeeded = p.HelpNeeded,
                HelpId = p.HelpId,
                HelpUrl = full ? p.HelpUrl : null,
                TrailerUrl = full ? p.TrailerUrl : null,
                TaskCount = full ? p.Tasks.Count() : 0,
                CompletedTasks = full ? p.Tasks.Count(t => t.CompletedAt != null) : 0,
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt,
                LatestNews = includeNews ? db.Updates.Where(u => u.ProjectId == p.Id)
                    .OrderByDescending(u => u.CreatedAt).Select(u => u.Headline ?? u.Body.Substring(0, 240)).FirstOrDefault() : null,
                HasCover = p.Cover != null,
                Website = full ? p.Website : null,
                FeedbackCount = db.Feedbacks.Count(f => f.ProjectId == p.Id && !f.IsHidden && f.HelpId == null),
                SupportCount = db.Interests.Count(i => i.ProjectId == p.Id && i.Supported),
                Supported = db.Interests.Any(i => i.ProjectId == p.Id && i.ProfileId == viewer && i.Supported),
                Following = db.Interests.Any(i => i.ProjectId == p.Id && i.ProfileId == viewer && i.Following),
                CanEdit = p.OwnerId == viewer || p.Members.Any(m => m.ProfileId == viewer),
            });
    }

    public async Task<List<ProjectFeedItem>> GetProjectsAsync(
        string? searchText, ProjectStage[] stages, bool onlyWithHelp, bool following = false,
        bool mine = false, int limit = 24)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var viewer = await account.GetUserIdAsync();
        if ((mine || following) && viewer is null) throw new UnauthorizedAccessException();
        var query = Cards(db, viewer, searchText: searchText, includeNews: following);
        if (stages.Length > 0) query = query.Where(p => stages.Contains(p.Stage));
        if (onlyWithHelp) query = query.Where(p => p.HelpId != null);
        if (following) query = query.Where(p => p.Following && !p.CanEdit);
        if (mine) query = query.Where(p => p.CanEdit);

        var ordered = following ? query.OrderByDescending(p => p.UpdatedAt) : query.OrderByDescending(p => p.CreatedAt);
        return await ordered.ThenBy(p => p.Id)
            .Take(limit).ToListAsync();
    }

    public async Task<PublicProfileDto?> GetPublicProfileAsync(Guid id, int limit = 24)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        await using var db = await dbFactory.CreateDbContextAsync();
        var header = await db.Profiles.Where(p => p.Id == id)
            .Select(p => new { p.DisplayName, p.Experience, p.Vertices, p.AvatarFrame, HasAvatar = p.Avatar != null }).SingleOrDefaultAsync();
        if (header is null) return null;

        var viewer = await account.GetUserIdAsync();
        var projects = await Cards(db, viewer, id)
            .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            .Take(limit + 1).ToListAsync();
        var hasMore = projects.Count > limit;
        if (hasMore) projects.RemoveAt(limit);
        return new(header.DisplayName, header.HasAvatar, projects, hasMore, header.Experience, viewer == id ? header.Vertices : null, header.AvatarFrame);
    }

    public async Task<ProjectFeedItem?> GetOwnedProjectAsync(Guid id)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await Cards(db, viewer, full: true).SingleOrDefaultAsync(p => p.Id == id && p.IsOwner);
    }

    public async Task<ProjectDetailsDto?> GetProjectAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var viewer = await account.GetUserIdAsync();
        var card = await Cards(db, viewer, full: true).SingleOrDefaultAsync(p => p.Id == id);
        if (card is null) return null;

        var members = await db.ProjectMembers.Where(m => m.ProjectId == id)
            .OrderBy(m => m.JoinedAt).Select(m => new TeamPerson(m.ProfileId, m.Profile.DisplayName, true, m.Profile.Experience, m.Profile.AvatarFrame)).ToListAsync();
        var query = db.Tasks.Where(t => t.ProjectId == id && !t.Project.IsHidden);
        List<TaskInfo> tasks = [];
        if (card.CanEdit)
        {
            tasks = await query.OrderBy(t => t.DueAt).ThenBy(t => t.CreatedAt)
                .Select(t => new TaskInfo(t.Id, t.Title, t.DueAt, t.AssigneeId,
                    t.CompletedAt != null ? WorkStage.Completed :
                    t.SubmittedAt != null ? WorkStage.Submitted : WorkStage.InProgress, t.Priority)).ToListAsync();
        }
        var updates = await db.Updates.Where(u => u.ProjectId == id)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new BlogPost(u.Id, u.AuthorId, u.Author.DisplayName, u.Body, u.CreatedAt,
                u.Stage, u.Headline, u.Link, u.FeedbackId, u.AuthorId == viewer)).ToListAsync();
        var comments = await db.Feedbacks.Where(f => f.ProjectId == id && !f.IsHidden)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new ProjectMessage(f.AuthorId, f.Author.DisplayName, f.Body, f.CreatedAt, f.Id, f.HelpId, f.HelpTopic, f.Author.Experience,
                db.RewardClaims.Where(c => c.SourceId == f.Id && RewardRules.Reviews.Contains(c.Kind))
                    .Select(c => (RewardKind?)c.Kind).FirstOrDefault(), f.Author.AvatarFrame)).ToListAsync();
        return new(card, members, tasks, viewer != null, updates,
            comments.Where(f => f.HelpId == null).ToList(), comments.Where(f => f.HelpId != null).ToList());
    }

    public async Task<List<AssignedTask>> GetMyTasksAsync()
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await TaskRules.AssignedTo(db.Tasks, viewer).ToListAsync();
    }

    public Task SetTaskPriorityAsync(Guid projectId, Guid taskId, TaskPriority priority) =>
        UpdateTaskAsync(projectId, taskId, (task, _) => TaskRules.SetPriority(task, priority));

    public async Task AddTaskAsync(Guid projectId, NewTaskInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var viewer = await account.RequireUserIdAsync();
        var members = await RequireTaskAccessAsync(db, projectId, viewer);
        if (input.Stage == WorkStage.Completed) await RequireCaptainAsync(db, projectId);
        var task = input.Create(members, DateTime.UtcNow);
        task.ProjectId = projectId;
        db.Tasks.Add(task);
        db.Remember(db.Record(viewer, task.Id, ActivityKind.TaskAdded, projectId, task.Title), "task", task.Id, true);
        await db.SaveChangesAsync();
    }

    public Task SetTaskStageAsync(Guid projectId, Guid taskId, WorkStage stage) =>
        UpdateTaskAsync(projectId, taskId, (task, _) => TaskRules.SetStage(task, stage, DateTime.UtcNow));

    public Task AssignTaskAsync(Guid projectId, Guid taskId, Guid? person) =>
        UpdateTaskAsync(projectId, taskId, (task, members) => TaskRules.Assign(task, person, members));

    private async Task UpdateTaskAsync(Guid projectId, Guid taskId, Action<ProjectTask, List<Guid>> change)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var viewer = await account.RequireUserIdAsync();
        var members = await RequireTaskAccessAsync(db, projectId, viewer);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM tasks WHERE id = {taskId} AND project_id = {projectId} FOR UPDATE");
        var task = await db.Tasks.SingleOrDefaultAsync(t => t.ProjectId == projectId && t.Id == taskId)
            ?? throw new ValidationException("Задача не найдена.");
        var before = new TaskVersion(task.Priority, task.AssigneeId, task.SubmittedAt, task.SubmittedById, task.CompletedAt);
        AdminEvent? entry = null;
        var wasInProgress = task.SubmittedAt == null;
        var submitted = !wasInProgress && task.CompletedAt == null && task.SubmittedById == task.AssigneeId;
        var previous = task.AssigneeId;
        var previousPriority = task.Priority;
        var wasComplete = task.CompletedAt != null;
        change(task, members);
        if (!wasComplete && task.CompletedAt != null) await RequireCaptainAsync(db, projectId);
        if (previous != task.AssigneeId)
            entry ??= db.Record(viewer, taskId, ActivityKind.AssigneeChanged, projectId, task.Title);
        if (previousPriority != task.Priority)
            entry ??= db.Record(viewer, taskId, ActivityKind.PriorityChanged, projectId,
                $"{task.Title}, {TaskRules.PriorityText(task.Priority)}");
        if (wasComplete != (task.CompletedAt != null) || wasInProgress != (task.SubmittedAt == null))
        {
            var next = task.CompletedAt != null ? WorkStage.Completed :
                task.SubmittedAt != null ? WorkStage.Submitted : WorkStage.InProgress;
            entry ??= db.Record(viewer, taskId, ActivityKind.TaskStageChanged, projectId, $"{task.Title}, {TaskRules.StageText(next)}");
        }
        if (entry != null) db.Remember(entry, "task", taskId, before);
        if (previous != task.AssigneeId || task.SubmittedAt == null)
            task.SubmittedById = null;
        if (wasInProgress && task.SubmittedAt != null && task.CompletedAt == null && previous == task.AssigneeId)
        {
            task.SubmittedById = viewer == task.AssigneeId ? viewer : null;
        }
        if (submitted && task.CompletedAt != null && task.AssigneeId is Guid person && members.Contains(person))
        {
            if (person != viewer)
                await RewardService.QueueAsync(db, projectId, taskId, person, RewardKind.Task, viewer);
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        experience.Publish(db);
    }

    private async Task RequireCaptainAsync(AppDbContext db, Guid projectId)
    {
        var viewer = await account.RequireUserIdAsync();
        if (!await db.Projects.AnyAsync(p => p.Id == projectId && !p.IsHidden &&
            (p.Team == null ? p.OwnerId : p.Team.OwnerId) == viewer))
            throw new ValidationException("Только капитан может подтвердить выполнение задачи.");
    }

    private static async Task<List<Guid>> RequireTaskAccessAsync(AppDbContext db, Guid projectId, Guid viewer)
    {
        return await db.Projects.Where(p => p.Id == projectId && !p.IsHidden &&
                (p.OwnerId == viewer || p.Members.Any(m => m.ProfileId == viewer)))
            .Select(p => p.Members.Select(m => m.ProfileId).ToList())
            .SingleOrDefaultAsync() ?? throw new ValidationException("Нет доступа к задачам проекта.");
    }

    public async Task SetInterestAsync(Guid projectId, bool? supported = null, bool? following = null)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockProjectAsync(db, projectId);
        var before = await db.Interests.AsNoTracking().SingleOrDefaultAsync(i =>
            i.ProjectId == projectId && i.ProfileId == viewer) ?? new ProjectInterest();
        // Atomic upsert keeps a simultaneous subscription and reaction independent.
        int rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO project_interests (project_id, profile_id, supported, following, supported_at)
            SELECT id, {viewer}, {supported ?? false}, {following ?? false}, CASE WHEN {supported ?? false} THEN now() END
            FROM projects WHERE id = {projectId} AND NOT is_hidden
                AND (NOT {following == true} OR (owner_id <> {viewer} AND NOT EXISTS (
                    SELECT 1 FROM project_members WHERE project_id = {projectId} AND profile_id = {viewer})))
            ON CONFLICT (project_id, profile_id) DO UPDATE SET
                supported_at = CASE WHEN {supported}::boolean IS NULL THEN project_interests.supported_at
                    WHEN NOT {supported}::boolean THEN NULL
                    ELSE COALESCE(project_interests.supported_at, now()) END,
                supported = COALESCE({supported}::boolean, project_interests.supported),
                following = COALESCE({following}::boolean, project_interests.following)
            WHERE project_interests.supported IS DISTINCT FROM COALESCE({supported}::boolean, project_interests.supported)
               OR project_interests.following IS DISTINCT FROM COALESCE({following}::boolean, project_interests.following)
            """);
        if (rows == 0)
        {
            if (!await db.Projects.AnyAsync(p => p.Id == projectId && !p.IsHidden &&
                (following != true || (p.OwnerId != viewer && !p.Members.Any(m => m.ProfileId == viewer)))))
                throw new ValidationException("Проект недоступен или вы в его команде.");
            return;
        }
        if (supported.HasValue && supported.Value != before.Supported)
            db.Remember(db.Record(viewer, projectId, supported.Value ? ActivityKind.Supported : ActivityKind.SupportRemoved, projectId),
                "support", viewer, new InterestVersion(before.Supported, before.SupportedAt), profile: viewer);
        if (following.HasValue && following.Value != before.Following)
            db.Remember(db.Record(viewer, projectId, following.Value ? ActivityKind.Followed : ActivityKind.Unfollowed, projectId),
                "follow", viewer, new InterestVersion(before.Following, null), profile: viewer);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static IQueryable<Project> Editable(AppDbContext db, Guid id, Guid viewer) =>
        db.Projects.Where(p => p.Id == id && !p.IsHidden &&
            (p.OwnerId == viewer || p.Members.Any(m => m.ProfileId == viewer)));

    public async Task SaveHelpAsync(Guid id, Guid? previous, string? topic, string? url)
    {
        if (topic is not null && (string.IsNullOrWhiteSpace(topic) || topic.Length > 500))
            throw new ValidationException("Опишите задачу в пределах 500 символов.");
        if (!ProjectText.IsAllowed(topic)) throw new ValidationException(ProjectText.LanguageError);
        if (!ProjectText.IsValidLink(url)) throw new ValidationException(ProjectText.LinkError);
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockProjectAsync(db, id);
        var project = await Editable(db, id, viewer).SingleOrDefaultAsync() ?? throw new UnauthorizedAccessException();
        if (project.HelpId != previous)
            throw new ValidationException("Запрос изменился. Обновите страницу.");
        var before = ProjectVersion.Capture(project);
        project.SetHelp(topic, url);
        if (project.HelpId != previous)
            db.Remember(db.Record(viewer, project.HelpId ?? previous!.Value, project.HelpId == null ? ActivityKind.HelpClosed :
                previous == null ? ActivityKind.HelpOpened : ActivityKind.HelpChanged, id), "project", id, before);
        project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // Не даём закрыть или заменить запрос между проверкой и записью отклика.
    private static Task LockProjectAsync(AppDbContext db, Guid id) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {id} FOR UPDATE");

    public async Task SaveTrailerAsync(Guid id, string? url)
    {
        if (!ProjectText.IsValidLink(url)) throw new ValidationException(ProjectText.LinkError);
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var link = ProjectText.Optional(url);
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockProjectAsync(db, id);
        var project = await Editable(db, id, viewer).SingleOrDefaultAsync() ?? throw new UnauthorizedAccessException();
        db.Remember(db.Record(viewer, id, ActivityKind.TrailerChanged, id), "project", id, ProjectVersion.Capture(project));
        project.TrailerUrl = link;
        project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task CommentAsync(Guid id, string body, Guid operationId, Guid? helpId = null)
    {
        if (body.Trim().Length is < 1 or > 2000)
            throw new ValidationException("Напишите сообщение в пределах 2000 символов.");
        if (!ProjectText.IsAllowed(body)) throw new ValidationException(ProjectText.LanguageError);
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        if (helpId != null) await LockProjectAsync(db, id);
        var project = await db.Projects.Where(p => p.Id == id && !p.IsHidden)
            .Select(p => new { p.HelpId, p.HelpNeeded, IsMember = p.OwnerId == viewer ||
                p.Members.Any(m => m.ProfileId == viewer) }).SingleOrDefaultAsync()
            ?? throw new ValidationException("Проект недоступен.");
        if (helpId != null && (project.HelpId != helpId || project.HelpNeeded == null || project.IsMember))
            throw new ValidationException("Отклик недоступен. Проверьте, открыт ли ещё этот запрос.");
        if (await db.Feedbacks.AnyAsync(f => f.Id == operationId && f.AuthorId == viewer)) return;
        db.Record(viewer, operationId, helpId == null ? ActivityKind.CommentAdded : ActivityKind.HelpResponse, id);
        db.Feedbacks.Add(new Feedback
        {
            Id = operationId, ProjectId = id, AuthorId = viewer, Body = body.Trim(),
            HelpId = helpId, HelpTopic = helpId == null ? null : project.HelpNeeded
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static void ValidatePost(string body, string? headline, string? link)
    {
        if (body.Trim().Length is < 1 or > 3000 || headline?.Length > 120)
            throw new ValidationException("Проверьте заголовок и текст записи.");
        if (!ProjectText.IsAllowed(body) || !ProjectText.IsAllowed(headline))
            throw new ValidationException(ProjectText.LanguageError);
        if (!ProjectText.IsValidLink(link)) throw new ValidationException(ProjectText.LinkError);
    }

    public Task EditPostAsync(Guid id, BlogPost original, string body, string? headline, string? link)
    {
        ValidatePost(body, headline, link);
        return ChangePostAsync(id, original, post =>
        {
            post.Headline = ProjectText.Optional(headline);
            post.Body = body.Trim();
            post.Link = ProjectText.Optional(link);
        });
    }

    public Task DeletePostAsync(Guid id, BlogPost original) => ChangePostAsync(id, original, null);

    private async Task ChangePostAsync(Guid id, BlogPost original, Action<ProjectUpdate>? edit)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockProjectAsync(db, id);
        if (!await Editable(db, id, viewer).AnyAsync()) throw new UnauthorizedAccessException();
        var post = await db.Updates.SingleOrDefaultAsync(u =>
            u.Id == original.Id && u.ProjectId == id && u.AuthorId == viewer)
            ?? throw new UnauthorizedAccessException();
        if (post.Body != original.Body || post.Headline != original.Headline || post.Link != original.Link)
            throw new ValidationException("Запись изменилась. Обновите страницу и проверьте текст.");
        var withdrawn = edit == null && await RewardService.WithdrawUpdateAsync(db, post.Id);
        var entry = db.Record(viewer, post.Id, edit == null ? ActivityKind.PostDeleted : ActivityKind.PostEdited, id);
        db.Remember(entry, "post", post.Id, new PostVersion(post.Body, post.Headline, post.Link,
            post.CreatedAt, post.Stage, post.FeedbackId, withdrawn), profile: post.AuthorId);
        if (edit == null) db.Updates.Remove(post);
        else edit(post);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task PublishAsync(Guid id, string body, ProjectStage stage, string? headline, Guid operationId,
        string? link = null, Guid? feedbackId = null)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockProjectAsync(db, id);
        var project = await Editable(db, id, viewer).SingleOrDefaultAsync() ?? throw new UnauthorizedAccessException();
        ValidatePost(body, headline, link);
        if (!Enum.IsDefined(stage)) throw new ValidationException("Выберите этап проекта.");
        if (feedbackId.HasValue && !await db.Feedbacks.AnyAsync(f => f.ProjectId == id &&
                f.Id == feedbackId && !f.IsHidden))
            throw new ValidationException("Этот ответ больше недоступен.");
        if (await db.Updates.AnyAsync(u => u.Id == operationId && u.AuthorId == viewer)) return;

        if (await db.ContentEvents.AnyAsync(e => e.TargetId == operationId && e.Action == nameof(ActivityKind.PostAdded)))
            throw new ContentChangedException();
        db.Remember(db.Record(viewer, operationId, ActivityKind.PostAdded, id), "post", operationId, true, profile: viewer);
        if (stage != project.Stage)
            db.Remember(db.Record(viewer, id, ActivityKind.StageChanged, id, ProjectStageText.Get(stage)),
                "project", id, ProjectVersion.Capture(project));
        var completing = stage == ProjectStage.Completed && project.Stage != stage;
        project.Stage = stage;
        project.UpdatedAt = DateTime.UtcNow;
        project.CompletedAt = stage == ProjectStage.Completed ? project.CompletedAt ?? project.UpdatedAt : null;
        db.Updates.Add(new ProjectUpdate
        {
            Id = operationId, ProjectId = id, AuthorId = viewer, Body = body.Trim(), Stage = stage,
            Headline = ProjectText.Optional(headline), Link = ProjectText.Optional(link), FeedbackId = feedbackId
        });
        await db.SaveChangesAsync();
        await RewardService.QueueAsync(db, id, operationId, viewer, RewardKind.Update);
        if (completing) await RewardService.QueueAsync(db, id, id, project.OwnerId, RewardKind.Completion);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}

public static class ProjectStageText
{
    public static string Get(ProjectStage stage) => stage switch
    {
        ProjectStage.Idea => "Идея",
        ProjectStage.InProgress => "В работе",
        ProjectStage.Testing => "Тестирование",
        ProjectStage.Completed => "Завершён",
        ProjectStage.OnHold => "На паузе",
        ProjectStage.Cancelled => "Отменён",
        _ => stage.ToString()
    };
}
