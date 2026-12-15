using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services;

public sealed record ProjectFeedItem(
    Guid Id,
    string Title,
    string Description,
    ProjectStage Stage,
    string OwnerName,
    string? HelpNeeded,
    DateTime CreatedAt,
    int MemberCount,
    int FeedbackCount,
    int LikeCount);

public sealed record ProjectDetailsDto(
    Guid Id,
    string Title,
    string Description,
    ProjectStage Stage,
    string OwnerName,
    string? HelpNeeded,
    DateTime CreatedAt,
    int MemberCount,
    int TaskCount,
    int FeedbackCount);

public sealed class ProjectService(
    IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<List<ProjectFeedItem>> GetProjectsAsync(
        string? searchText,
        ProjectStage? stage,
        bool onlyWithHelp)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        IQueryable<Project> query = db.Projects
            .AsNoTracking()
            .Where(p => !p.IsHidden);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            string pattern = $"%{searchText.Trim()}%";

            query = query.Where(p =>
                EF.Functions.ILike(p.Title, pattern) ||
                EF.Functions.ILike(p.Description, pattern));
        }

        if (stage.HasValue)
        {
            query = query.Where(p => p.Stage == stage.Value);
        }

        if (onlyWithHelp)
        {
            query = query.Where(p =>
                p.HelpNeeded != null && p.HelpNeeded != "");
        }

        return await query
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new ProjectFeedItem(
                p.Id,
                p.Title,
                p.Description,
                p.Stage,
                p.Owner.DisplayName,
                p.HelpNeeded,
                p.CreatedAt,
                p.Members.Count,
                db.Feedbacks.Count(f => f.ProjectId == p.Id),
                0 // Пока лайки не храним в БД
            ))
            .ToListAsync();
    }

    public async Task<ProjectDetailsDto?> GetProjectAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.Projects
            .AsNoTracking()
            .Where(p => p.Id == id && !p.IsHidden)
            .Select(p => new ProjectDetailsDto(
                p.Id,
                p.Title,
                p.Description,
                p.Stage,
                p.Owner.DisplayName,
                p.HelpNeeded,
                p.CreatedAt,
                p.Members.Count,
                p.Tasks.Count,
                db.Feedbacks.Count(f => f.ProjectId == p.Id)))
            .FirstOrDefaultAsync();
    }
}

public static class ProjectStageText
{
    public static string Get(ProjectStage stage) => stage switch
    {
        ProjectStage.Idea => "Идея",
        ProjectStage.InProgress => "В разработке",
        ProjectStage.Testing => "Тестирование",
        ProjectStage.Completed => "Завершён",
        ProjectStage.OnHold => "Приостановлен",
        ProjectStage.Cancelled => "Отменён",
        _ => stage.ToString()
    };
}