using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;

namespace Polygon.Services;

public sealed partial class RewardService(IDbContextFactory<AppDbContext> factory,
    CurrentAccountService current, AdminService admin, ExperienceChanges experience)
{
    // Serialize only reward decisions. The lock also covers quotas across different projects.
    private static Task LockAsync(AppDbContext db)
    {
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException();
        return db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(781320114)");
    }

    internal static async Task QueueAsync(AppDbContext db, Guid project, Guid source, Guid recipient,
        RewardKind kind, Guid? confirmer = null)
    {
        await LockAsync(db);
        var reviews = RewardRules.Reviews;
        if (await db.RewardClaims.AnyAsync(c => c.SourceId == source &&
            (c.Kind == kind || (reviews.Contains(kind) && reviews.Contains(c.Kind))))) return;
        var claim = new RewardClaim { ProjectId = project, SourceId = source, RecipientId = recipient,
            Kind = kind, ConfirmedBy = confirmer };
        db.RewardClaims.Add(claim);
        if (confirmer != null)
        {
            if (recipient == confirmer) throw new UnauthorizedAccessException();
            await DecideAsync(db, claim, null, true, "Подтверждено участником проекта");
        }
    }

    internal static async Task<bool> WithdrawUpdateAsync(AppDbContext db, Guid postId)
    {
        await LockAsync(db);
        var claim = await db.RewardClaims.SingleOrDefaultAsync(c => c.Kind == RewardKind.Update &&
            c.SourceId == postId && c.Status == RewardStatus.Pending);
        if (claim != null) await DecideAsync(db, claim, null, false, "Автор удалил запись");
        return claim != null;
    }

    internal static async Task ReopenRejectedAsync(AppDbContext db, Guid claimId)
    {
        await LockAsync(db);
        var claim = await db.RewardClaims.SingleOrDefaultAsync(c => c.Id == claimId &&
            c.Status == RewardStatus.Rejected && c.ReviewerId != null) ?? throw new ContentChangedException();
        if (claim.Kind == RewardKind.Update && !await db.Updates.AnyAsync(u => u.Id == claim.SourceId))
            throw new ValidationException("Сначала восстановите запись блога.");
        claim.Status = RewardStatus.Pending;
        claim.ReviewerId = null;
        claim.ReviewedAt = null;
        claim.Reason = null;
    }

    internal static async Task ReopenUpdateAsync(AppDbContext db, Guid postId)
    {
        await LockAsync(db);
        var claim = await db.RewardClaims.SingleOrDefaultAsync(c => c.Kind == RewardKind.Update &&
            c.SourceId == postId && c.Status == RewardStatus.Rejected && c.ReviewerId == null &&
            c.Reason == "Автор удалил запись");
        if (claim == null) throw new ContentChangedException();
        claim.Status = RewardStatus.Pending;
        claim.ReviewedAt = null;
        claim.Reason = null;
    }

    public async Task MarkAsync(Guid feedbackId, RewardKind kind)
    {
        if (!RewardRules.Reviews.Contains(kind)) throw new ValidationException("Выберите вид помощи.");
        var viewer = await current.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db);
        var feedback = await db.Feedbacks.SingleOrDefaultAsync(f => f.Id == feedbackId && !f.IsHidden &&
            !f.Project.IsHidden && f.Project.OwnerId == viewer && f.AuthorId != viewer &&
            !f.Project.Members.Any(m => m.ProfileId == f.AuthorId)) ?? throw new UnauthorizedAccessException();
        await QueueAsync(db, feedback.ProjectId, feedback.Id, feedback.AuthorId, kind, viewer);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        experience.Publish(db);
    }

    private static async Task<bool> LimitedAsync(AppDbContext db, RewardClaim claim)
    {
        var now = DateTime.UtcNow;
        var start = now.AddDays(-7);
        var paid = db.RewardClaims.Where(c => c.ReviewedAt >= start && c.Status == RewardStatus.Granted);
        var id = claim.RecipientId;
        var mine = paid.Where(c => c.RecipientId == id && c.Kind == claim.Kind);
        if (claim.Kind == RewardKind.Publication) return await mine.CountAsync() >= 2;
        if (claim.Kind == RewardKind.Update)
            return await mine.AnyAsync(c => c.ProjectId == claim.ProjectId && c.ReviewedAt >= now.AddHours(-48));
        if (claim.Kind == RewardKind.Task)
            return await mine.CountAsync(c => c.ReviewedAt >= now.AddDays(-1)) >= 5;
        if (!RewardRules.Reviews.Contains(claim.Kind)) return false;
        var actor = claim.ConfirmedBy;
        if (await paid.CountAsync(c => RewardRules.Reviews.Contains(c.Kind) &&
            ((c.ConfirmedBy == actor && c.RecipientId == id) || (c.ConfirmedBy == id && c.RecipientId == actor))) >= 2)
            return true;
        var limit = claim.Kind switch { RewardKind.Bug => 3, RewardKind.Testing => 2, _ => 5 };
        return await mine.CountAsync(c => c.ReviewedAt >= now.AddDays(-1)) >= limit ||
            (claim.Kind == RewardKind.Testing && await db.RewardClaims.AnyAsync(c => c.Kind == RewardKind.Testing &&
                c.Status == RewardStatus.Granted && c.ProjectId == claim.ProjectId && c.RecipientId == id));
    }

    private static async Task DecideAsync(AppDbContext db, RewardClaim claim, Guid? actor, bool accept, string reason)
    {
        if (claim.Status != RewardStatus.Pending) throw new ValidationException("Заявка уже обработана.");
        claim.ReviewerId = actor;
        claim.ReviewedAt = DateTime.UtcNow;
        claim.Reason = reason;
        if (!accept)
        {
            claim.Status = RewardStatus.Rejected;
            var rejection = db.Record(actor, claim.Id, ActivityKind.RewardRejected, claim.ProjectId, RewardRules.Label(claim.Kind));
            if (actor.HasValue) db.Remember(rejection, "claim", claim.Id, true);
            return;
        }

        var project = await db.Projects.Where(p => p.Id == claim.ProjectId && !p.IsHidden)
            .Select(p => new { p.OwnerId, p.Stage, p.TeamId }).SingleOrDefaultAsync()
            ?? throw new ValidationException("Проект скрыт или удалён.");
        if (claim.Kind == RewardKind.Completion && project.Stage != ProjectStage.Completed)
            throw new ValidationException("Проект снова в работе.");
        if (claim.Kind == RewardKind.Update && !await db.Updates.AnyAsync(u => u.Id == claim.SourceId &&
            u.ProjectId == claim.ProjectId && u.AuthorId == claim.RecipientId))
            throw new ValidationException("Новость недоступна.");

        var members = await db.ProjectMembers.Where(m => m.ProjectId == claim.ProjectId)
            .Select(m => m.ProfileId).ToListAsync();
        members.Add(project.OwnerId);
        var support = RewardRules.Threshold(claim.Kind) > 0;
        Guid[] recipients = [claim.RecipientId];
        if (claim.Kind == RewardKind.Completion)
            recipients = members.Distinct().Order().ToArray();
        if (support)
        {
            // Active members share the fund. A completed task must have an independent confirmation.
            recipients = await db.Profiles.Where(p => members.Contains(p.Id) && (p.Id == project.OwnerId ||
                db.RewardClaims.Any(c => c.ProjectId == claim.ProjectId && c.RecipientId == p.Id &&
                    c.Status == RewardStatus.Granted && (c.Kind == RewardKind.Update || c.Kind == RewardKind.Task))))
                .OrderBy(p => p.Id).Select(p => p.Id).ToArrayAsync();
        }
        if (await LimitedAsync(db, claim))
        {
            claim.Status = RewardStatus.Rejected;
            claim.Reason = "Достигнут лимит начислений";
            db.Record(actor ?? claim.ConfirmedBy, claim.Id, ActivityKind.RewardRejected, claim.ProjectId,
                $"{RewardRules.Label(claim.Kind)}, достигнут лимит");
            return;
        }
        bool first = claim.Kind == RewardKind.Publication && !await db.RewardEntries.AnyAsync(e =>
            e.Kind == RewardKind.Publication && e.ProfileId == claim.RecipientId);
        var (xp, vertices) = RewardRules.Amount(claim.Kind, first);
        var profiles = await db.Profiles.Where(p => recipients.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        if (profiles.Count != recipients.Length) throw new ValidationException("Профиль недоступен.");
        for (int i = 0; i < recipients.Length; i++)
        {
            var profile = profiles[recipients[i]];
            int Share(int total) => support ? total / recipients.Length + (i < total % recipients.Length ? 1 : 0) : total;
            Apply(db, profile, new RewardEntry { ClaimId = claim.Id, Kind = claim.Kind,
                ActorId = actor ?? claim.ConfirmedBy, Experience = Share(xp), Vertices = Share(vertices), Reason = reason });
        }
        claim.Status = RewardStatus.Granted;
    }

    private static void Apply(AppDbContext db, Profile profile, RewardEntry entry)
    {
        entry.ProfileId = profile.Id;
        profile.Experience = checked(profile.Experience + entry.Experience);
        profile.Vertices = checked(profile.Vertices + entry.Vertices);
        if (profile.Experience < 0 || profile.Vertices < 0) throw new ValidationException("Недостаточно средств или опыта.");
        if (entry.Experience < 0 && profile.AvatarFrame is { } code &&
            ShopCatalog.Find(code).Level > Rank.From(profile.Experience).Level)
            profile.AvatarFrame = null;
        db.RewardEntries.Add(entry);
        var activity = entry.Kind switch
        {
            RewardKind.Purchase => ActivityKind.Purchase,
            RewardKind.Adjustment => ActivityKind.BalanceChanged,
            RewardKind.Reversal => ActivityKind.Reversal,
            RewardKind.Freeze => ActivityKind.Freeze,
            RewardKind.Unfreeze => ActivityKind.Unfreeze,
            _ => ActivityKind.RewardGranted
        };
        var detail = entry.Kind is RewardKind.Freeze or RewardKind.Unfreeze ? null :
            $"{RewardRules.Label(entry.Kind)}, {entry.Experience:+0;-0;0} XP, {entry.Vertices:+0;-0;0} V";
        // One journal event per ledger row. Older events have no reliable ledger link.
        db.Record(entry.ActorId, profile.Id, activity, detail: detail, eventId: entry.Id);
    }

    internal async Task CheckSupportAsync(AppDbContext db, AuthDbContext auth, Guid projectId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db);
        var owner = await db.Projects.Where(p => p.Id == projectId && !p.IsHidden)
            .Select(p => (Guid?)p.OwnerId).SingleOrDefaultAsync();
        if (owner == null) return;
        var now = DateTime.UtcNow;
        var supporters = await db.Interests.Where(i => i.ProjectId == projectId && i.Supported &&
            i.SupportedAt <= now.AddHours(-24) && i.ProfileId != owner &&
            !db.ProjectMembers.Any(m => m.ProjectId == projectId && m.ProfileId == i.ProfileId) &&
            db.Profiles.Any(p => p.Id == i.ProfileId && p.RegisteredAt <= now.AddHours(-72)))
            .Select(i => i.ProfileId).ToArrayAsync();
        var count = await auth.Users.CountAsync(u => supporters.Contains(u.Id) && u.EmailConfirmed && !u.IsBlocked && !u.IsDeleted);
        foreach (var kind in RewardRules.Support)
        {
            if (count < RewardRules.Threshold(kind) ||
                await db.RewardClaims.AnyAsync(c => c.SourceId == projectId && c.Kind == kind)) continue;
            var claim = new RewardClaim { Kind = kind, ProjectId = projectId, SourceId = projectId, RecipientId = owner.Value };
            db.RewardClaims.Add(claim);
            await DecideAsync(db, claim, null, true, "Порог поддержки");
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        experience.Publish(db);
    }
}
