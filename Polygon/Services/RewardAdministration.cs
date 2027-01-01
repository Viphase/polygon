using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services;

public record RewardBalance(string Name, long Experience, long Vertices, bool Frozen);
public record ClaimRow(RewardClaim Claim, string? Title, string? Text, string? Name);
public record EntryRow(RewardEntry Entry, string? Name, Guid? Project, bool Cancelled);
public record RewardReport(long Experience, long Vertices, int Pending, int Limited, int[] Levels,
    RewardBalance? Balance, List<ClaimRow> Decisions, List<EntryRow> Entries, long EarnedXp, long EarnedVertices);

public sealed partial class RewardService
{
    private async Task<Guid> AdminAsync()
    {
        await admin.RequireAdminAsync();
        return await current.RequireUserIdAsync();
    }

    private static string Reason(string reason) => reason.Trim().Length is >= 3 and <= 300
        ? reason.Trim() : throw new ValidationException("Укажите причину от 3 до 300 символов.");

    public async Task<RewardStatus> ReviewAsync(Guid id, bool approve, string reason)
    {
        var actor = await AdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db);
        var claim = await db.RewardClaims.SingleOrDefaultAsync(c => c.Id == id && c.Kind != RewardKind.Moderation) ??
            throw new ValidationException("Заявка не найдена.");
        await DecideAsync(db, claim, actor, approve, Reason(reason));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        experience.Publish(db);
        return claim.Status;
    }

    public async Task AdjustAsync(Guid id, Guid operation, long xp, long vertices, string reason,
        RewardKind kind = RewardKind.Adjustment, Guid? reverse = null)
    {
        var actor = await AdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db);
        if (await db.RewardEntries.AnyAsync(e => e.Id == operation)) return;
        var profile = await db.Profiles.SingleOrDefaultAsync(p => p.Id == id)
            ?? throw new ValidationException("Профиль не найден.");
        var entry = new RewardEntry { Id = operation, ActorId = actor, Kind = kind, Reason = Reason(reason) };
        switch (kind)
        {
            case RewardKind.Reversal:
                var original = await db.RewardEntries.SingleOrDefaultAsync(e => e.Id == reverse && e.ProfileId == id);
                if (original == null || original.Kind is RewardKind.Purchase or RewardKind.Reversal or RewardKind.Freeze or RewardKind.Unfreeze ||
                    await db.RewardEntries.AnyAsync(e => e.ReversesId == reverse))
                    throw new ValidationException("Операцию нельзя отменить.");
                entry.ReversesId = original.Id;
                entry.Experience = -original.Experience;
                entry.Vertices = -original.Vertices;
                if (original.ClaimId != null && !await db.RewardEntries.AnyAsync(e => e.ClaimId == original.ClaimId &&
                    e.Id != original.Id && !db.RewardEntries.Any(r => r.ReversesId == e.Id)))
                {
                    var claim = await db.RewardClaims.SingleAsync(c => c.Id == original.ClaimId);
                    claim.Status = RewardStatus.Reversed;
                }
                break;
            case RewardKind.Freeze:
            case RewardKind.Unfreeze:
                if (reverse.HasValue)
                {
                    var last = await db.RewardEntries.Where(e => e.ProfileId == id &&
                            (e.Kind == RewardKind.Freeze || e.Kind == RewardKind.Unfreeze))
                        .OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).FirstOrDefaultAsync();
                    if (last == null || last.Id != reverse || last.Kind == kind)
                        throw new ValidationException("Состояние счёта уже изменено.");
                }
                if (profile.SpendingFrozen == (kind == RewardKind.Freeze))
                    throw new ValidationException("Состояние счёта уже изменено.");
                profile.SpendingFrozen = kind == RewardKind.Freeze;
                break;
            case RewardKind.Adjustment:
                if ((xp == 0 && vertices == 0) || xp is < -1000000 or > 1000000 || vertices is < -1000000 or > 1000000)
                    throw new ValidationException("Укажите изменение до 1 000 000 за операцию.");
                entry.Experience = xp;
                entry.Vertices = vertices;
                break;
            default: throw new ValidationException("Неизвестная операция.");
        }
        Apply(db, profile, entry);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        experience.Publish(db);
    }

    public async Task<RewardReport> ReportAsync(Guid? id, RewardStatus status, int page, RewardKind? kind,
        Guid? actor, DateTime? since, Guid? project, int limit = 20)
    {
        await AdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var profiles = db.Profiles.AsNoTracking();
        var balance = await profiles.Where(p => p.Id == id)
            .Select(p => new RewardBalance(p.DisplayName, p.Experience, p.Vertices, p.SpendingFrozen)).SingleOrDefaultAsync();
        var claims = db.RewardClaims.AsNoTracking().Where(c => c.Kind != RewardKind.Moderation);
        var decisions = claims.Where(c => c.Status == status && (id == null || c.RecipientId == id ||
            db.RewardEntries.Any(r => r.ClaimId == c.Id && r.ProfileId == id)));
        var ledger = db.RewardEntries.AsNoTracking();
        var entries = ledger.Where(e => id == null || e.ProfileId == id);
        if (kind != null) { decisions = decisions.Where(c => c.Kind == kind); entries = entries.Where(e => e.Kind == kind); }
        if (actor != null)
        {
            decisions = decisions.Where(c => c.ReviewerId == actor || c.ConfirmedBy == actor);
            entries = entries.Where(e => e.ActorId == actor);
        }
        if (since != null)
        {
            decisions = decisions.Where(c => c.CreatedAt >= since);
            entries = entries.Where(e => e.CreatedAt >= since);
        }
        if (project != null)
        {
            decisions = decisions.Where(c => c.ProjectId == project);
            entries = entries.Where(e => claims.Any(c => c.Id == e.ClaimId && c.ProjectId == project));
        }
        var rows = await decisions.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
            .Skip(page * 20).Take(limit + 1).Select(c => new ClaimRow(c,
                db.Projects.Where(p => p.Id == c.ProjectId && !p.IsHidden).Select(p => p.Title).FirstOrDefault(),
                db.Updates.Where(u => c.Kind == RewardKind.Update && u.Id == c.SourceId &&
                    db.Projects.Any(p => p.Id == u.ProjectId && !p.IsHidden)).Select(u => u.Body).FirstOrDefault(),
                profiles.Where(p => p.Id == c.RecipientId).Select(p => p.DisplayName).FirstOrDefault())).ToListAsync();
        var history = await entries.OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id)
            .Skip(page * 20).Take(limit + 1).Select(e => new EntryRow(e,
                profiles.Where(p => p.Id == e.ProfileId).Select(p => p.DisplayName).FirstOrDefault(),
                claims.Where(c => c.Id == e.ClaimId).Select(c => (Guid?)c.ProjectId).FirstOrDefault(),
                ledger.Any(r => r.ReversesId == e.Id))).ToListAsync();
        var levels = new int[10];
        foreach (var group in await profiles.GroupBy(p => p.Experience).Select(g => new { g.Key, Count = g.Count() }).ToListAsync())
            levels[Rank.From(group.Key).Level - 1] += group.Count;
        return new(await profiles.SumAsync(p => p.Experience), await profiles.SumAsync(p => p.Vertices),
            await claims.CountAsync(c => c.Status == RewardStatus.Pending),
            await claims.CountAsync(c => c.Status == RewardStatus.Rejected && c.Reason == "Достигнут лимит начислений"),
            levels, balance, rows, history, await entries.Where(e => e.Experience > 0).SumAsync(e => e.Experience),
            await entries.Where(e => e.Vertices > 0).SumAsync(e => e.Vertices));
    }
}
