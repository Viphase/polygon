using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using System.ComponentModel.DataAnnotations;

namespace Polygon.Services;

public record Submission(Guid Id, string Title, string Author, string Description, string? Website,
    string? Help, ProjectStage Stage, bool HasCover, RewardStatus Status, string? Reason, string? Trailer, string? Survey);

public sealed partial class RewardService
{
    public async Task<List<Submission>> SubmissionsAsync(bool moderate, int page, int limit = 10)
    {
        var viewer = moderate ? await AdminAsync() : await current.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await (from c in db.RewardClaims
            join p in db.Projects on c.ProjectId equals p.Id
            where c.Kind == RewardKind.Moderation && p.IsHidden &&
                (moderate ? c.Status == RewardStatus.Pending :
                    p.OwnerId == viewer && (c.Status == RewardStatus.Pending || c.Status == RewardStatus.Rejected))
            orderby c.CreatedAt descending, c.Id
            select new Submission(p.Id, p.Title, p.Owner.DisplayName, p.Description, p.Website, p.HelpNeeded,
                p.Stage, p.Cover != null, c.Status, c.Reason, p.TrailerUrl, p.HelpUrl))
            .Skip(page * 10).Take(limit + 1).ToListAsync();
    }

    public async Task<string?> ReviewCoverAsync(Guid id)
    {
        await AdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var image = await db.Projects.Where(p => p.Id == id && p.IsHidden && db.RewardClaims.Any(c =>
            c.ProjectId == id && c.Kind == RewardKind.Moderation && c.Status == RewardStatus.Pending))
            .Select(p => p.Cover).SingleOrDefaultAsync();
        return image == null ? null : "data:image/jpeg;base64," + Convert.ToBase64String(image);
    }

    public async Task ModerateAsync(Guid id, bool approve, string reason)
    {
        var actor = await AdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM projects WHERE id = {id} FOR UPDATE");
        await LockAsync(db);
        var decision = await db.RewardClaims.SingleOrDefaultAsync(c => c.ProjectId == id &&
            c.Kind == RewardKind.Moderation && c.Status == RewardStatus.Pending)
            ?? throw new ValidationException("Заявка уже рассмотрена.");
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id && p.IsHidden)
            ?? throw new ValidationException("Проект недоступен.");
        var entry = db.Record(actor, id, approve ? ActivityKind.ProjectPublished : ActivityKind.ProjectDeclined, id);
        if (!approve) db.Remember(entry, "claim", decision.Id, true);
        decision.ReviewerId = actor;
        decision.ReviewedAt = DateTime.UtcNow;
        decision.Reason = approve ? "Проект опубликован" : Reason(reason);
        decision.Status = approve ? RewardStatus.Granted : RewardStatus.Rejected;
        if (approve)
        {
            project.IsHidden = false;
            project.CreatedAt = project.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            var publication = new RewardClaim { ProjectId = id, SourceId = id,
                RecipientId = project.OwnerId, Kind = RewardKind.Publication };
            db.RewardClaims.Add(publication);
            await DecideAsync(db, publication, actor, true, decision.Reason);
            if (project.Stage == ProjectStage.Completed)
                await QueueAsync(db, id, id, project.OwnerId, RewardKind.Completion);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        experience.Publish(db);
    }
}
