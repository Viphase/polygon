using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Services.Projects;
using Polygon.Data;

namespace Polygon.Services;

public sealed record ProjectFeedItem
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required ProjectStage Stage { get; init; }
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

public sealed record ProjectMessage(Guid AuthorId, string Author, string Body, DateTime CreatedAt, ProjectStage? Stage = null, Guid Id = default);

public sealed record PublicProfileDto(string DisplayName, bool HasAvatar, List<ProjectFeedItem> Projects, bool HasMore);

public sealed record ProjectDetailsDto(
    ProjectFeedItem Project, List<TeamPerson> Members, List<TaskInfo> Tasks, int TaskCount, int CompletedTasks,
    List<ProjectMessage> Updates, List<ProjectMessage> Comments);

public sealed class ProjectService(
    IDbContextFactory<AppDbContext> dbFactory, CurrentAccountService account)
{
    private static IQueryable<ProjectFeedItem> Cards(AppDbContext db, Guid? viewer, Guid? profileId = null)
    {
        var projects = db.Projects.AsNoTracking().Where(p => !p.IsHidden);
        if (profileId is Guid id)
            projects = projects.Where(p => p.OwnerId == id || p.Members.Any(m => m.ProfileId == id));

        return projects
            .Select(p => new ProjectFeedItem
            {
                Id = p.Id,
                Title = p.Title,
                Description = p.Description,
                Stage = p.Stage,
                OwnerId = p.OwnerId,
                OwnerName = p.Owner.DisplayName,
                TeamName = p.Team == null ? null : p.Team.Name,
                HelpNeeded = p.HelpNeeded,
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt,
                LatestNews = db.Updates.Where(u => u.ProjectId == p.Id)
                    .OrderByDescending(u => u.CreatedAt).Select(u => u.Body).FirstOrDefault(),
                HasCover = p.Cover != null,
                Website = p.Website,
                FeedbackCount = db.Feedbacks.Count(f => f.ProjectId == p.Id && !f.IsHidden),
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
        var query = Cards(db, viewer);
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            string pattern = $"%{searchText.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Title, pattern)
                || EF.Functions.ILike(p.Description, pattern)
                || EF.Functions.ILike(p.OwnerName, pattern)
                || (p.TeamName != null && EF.Functions.ILike(p.TeamName, pattern))
                || (p.HelpNeeded != null && EF.Functions.ILike(p.HelpNeeded, pattern)));
        }
        if (stages.Length > 0) query = query.Where(p => stages.Contains(p.Stage));
        if (onlyWithHelp) query = query.Where(p => p.HelpNeeded != null && p.HelpNeeded != "");
        if (following) query = query.Where(p => p.Following);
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
            .Select(p => new { p.DisplayName, HasAvatar = p.Avatar != null }).SingleOrDefaultAsync();
        if (header is null) return null;

        var projects = await Cards(db, await account.GetUserIdAsync(), id)
            .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            .Take(limit + 1).ToListAsync();
        var hasMore = projects.Count > limit;
        if (hasMore) projects.RemoveAt(limit);
        return new(header.DisplayName, header.HasAvatar, projects, hasMore);
    }

    public async Task<ProjectDetailsDto?> GetProjectAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var card = await Cards(db, await account.GetUserIdAsync()).SingleOrDefaultAsync(p => p.Id == id);
        if (card is null) return null;

        var members = await db.ProjectMembers.Where(m => m.ProjectId == id)
            .OrderBy(m => m.JoinedAt).Select(m => new TeamPerson(m.ProfileId, m.Profile.DisplayName, true)).ToListAsync();
        var query = db.Tasks.Where(t => t.ProjectId == id && !t.Project.IsHidden);
        List<TaskInfo> tasks = [];
        int total, completed;
        if (card.CanEdit)
        {
            tasks = await query.OrderBy(t => t.DueAt).ThenBy(t => t.CreatedAt)
                .Select(t => new TaskInfo(t.Id, t.Title, t.DueAt, t.AssigneeId,
                    t.CompletedAt != null ? WorkStage.Completed :
                    t.SubmittedAt != null ? WorkStage.Submitted : WorkStage.InProgress, t.Priority)).ToListAsync();
            total = tasks.Count;
            completed = tasks.Count(t => t.Stage == WorkStage.Completed);
        }
        else
        {
            var counts = await query.GroupBy(t => t.ProjectId)
                .Select(g => new { Total = g.Count(), Done = g.Count(t => t.CompletedAt != null) })
                .SingleOrDefaultAsync();
            total = counts?.Total ?? 0;
            completed = counts?.Done ?? 0;
        }
        var updates = await db.Updates.Where(u => u.ProjectId == id)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new ProjectMessage(u.AuthorId, u.Author.DisplayName, u.Body, u.CreatedAt, u.Stage, u.Id)).ToListAsync();
        var comments = await db.Feedbacks.Where(f => f.ProjectId == id && !f.IsHidden)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new ProjectMessage(f.AuthorId, f.Author.DisplayName, f.Body, f.CreatedAt, null, f.Id)).ToListAsync();
        return new(card, members, tasks, total, completed, updates, comments);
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
        var members = await RequireTaskAccessAsync(db, projectId);
        var task = input.Create(members, DateTime.UtcNow);
        task.ProjectId = projectId;
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
    }

    public Task SetTaskStageAsync(Guid projectId, Guid taskId, WorkStage stage) =>
        UpdateTaskAsync(projectId, taskId, (task, _) => TaskRules.SetStage(task, stage, DateTime.UtcNow));

    public Task AssignTaskAsync(Guid projectId, Guid taskId, Guid? person) =>
        UpdateTaskAsync(projectId, taskId, (task, members) => TaskRules.Assign(task, person, members));

    private async Task UpdateTaskAsync(Guid projectId, Guid taskId, Action<ProjectTask, List<Guid>> change)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var members = await RequireTaskAccessAsync(db, projectId);
        var task = await db.Tasks.SingleOrDefaultAsync(t => t.ProjectId == projectId && t.Id == taskId)
            ?? throw new ValidationException("Задача не найдена.");
        change(task, members);
        await db.SaveChangesAsync();
    }

    private async Task<List<Guid>> RequireTaskAccessAsync(AppDbContext db, Guid projectId)
    {
        var viewer = await account.RequireUserIdAsync();
        return await db.Projects.Where(p => p.Id == projectId && !p.IsHidden &&
                (p.OwnerId == viewer || p.Members.Any(m => m.ProfileId == viewer)))
            .Select(p => p.Members.Select(m => m.ProfileId).ToList())
            .SingleOrDefaultAsync() ?? throw new ValidationException("Нет доступа к задачам проекта.");
    }

    public async Task SetInterestAsync(Guid projectId, bool? supported = null, bool? following = null)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        // Atomic upsert keeps a simultaneous subscription and reaction independent.
        int rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO project_interests (project_id, profile_id, supported, following)
            SELECT id, {viewer}, {supported ?? false}, {following ?? false}
            FROM projects WHERE id = {projectId} AND NOT is_hidden
            ON CONFLICT (project_id, profile_id) DO UPDATE SET
                supported = COALESCE({supported}::boolean, project_interests.supported),
                following = COALESCE({following}::boolean, project_interests.following)
            """);
        if (rows == 0) throw new InvalidOperationException("Проект недоступен.");
    }

    public async Task CommentAsync(Guid id, string body, Guid operationId)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (body.Trim().Length is < 1 or > 2000 ||
            !await db.Projects.AnyAsync(p => p.Id == id && !p.IsHidden))
            throw new InvalidOperationException("Проверьте текст отзыва и доступность проекта.");
        if (!ProjectText.IsAllowed(body)) throw new ValidationException(ProjectText.LanguageError);
        if (await db.Feedbacks.AnyAsync(f => f.Id == operationId && f.AuthorId == viewer)) return;
        db.Feedbacks.Add(new Feedback { Id = operationId, ProjectId = id, AuthorId = viewer, Body = body.Trim() });
        await db.SaveChangesAsync();
    }

    public async Task PublishAsync(Guid id, string body, ProjectStage stage, string? help, Guid operationId)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id && !p.IsHidden &&
            (p.OwnerId == viewer || p.Members.Any(m => m.ProfileId == viewer)));
        if (project is null) throw new UnauthorizedAccessException();
        if (body.Trim().Length is < 1 or > 3000 || help?.Length > 500 || !Enum.IsDefined(stage))
            throw new InvalidOperationException("Проверьте текст новости и этап проекта.");
        if (!ProjectText.IsAllowed(body) || !ProjectText.IsAllowed(help))
            throw new ValidationException(ProjectText.LanguageError);
        if (await db.Updates.AnyAsync(u => u.Id == operationId && u.AuthorId == viewer)) return;

        project.Stage = stage;
        project.HelpNeeded = string.IsNullOrWhiteSpace(help) ? null : help.Trim();
        project.UpdatedAt = DateTime.UtcNow;
        project.CompletedAt = stage == ProjectStage.Completed ? project.CompletedAt ?? project.UpdatedAt : null;
        db.Updates.Add(new ProjectUpdate
        {
            Id = operationId, ProjectId = id, AuthorId = viewer, Body = body.Trim(), Stage = stage
        });
        await db.SaveChangesAsync();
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
