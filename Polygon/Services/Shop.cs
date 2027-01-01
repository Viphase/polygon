using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services;

public enum ShopSlot { Frame, Card, Tasks }
public enum Rarity { Pebble, Shard, Crystal, Gem, Diamond }

public record ShopItem(string Code, string Collection, ShopSlot Slot, Rarity Rarity, int Price, int Design, int Level = 0)
{
    public string Description => $"{Collection}, {Rarity}" + (Slot switch
    {
        ShopSlot.Card => ", Лента",
        ShopSlot.Tasks => ", Задачи",
        _ when Level > 0 => $", Уровень {Level}",
        _ => ""
    });
}
public record ShopProject(Guid Id, string Title, string? CardSkin, string? TaskSkin);
public record Purchase(string Code, DateTime Date, long Cost);
public record ShopState(Guid Id, long Experience, long Balance, bool Frozen, string? Frame,
    List<Purchase> Purchases, List<ShopProject> Projects);

public static class ShopCatalog
{
    public static IReadOnlyList<ShopItem> Items { get; } = Build().ToList().AsReadOnly();

    // Level frames are entitlements, never zero-price products.
    public static IReadOnlyList<ShopItem> LevelFrames { get; } = Enumerable.Range(1, 10)
        .Select(level => new ShopItem($"level-{level}", "Аметист", ShopSlot.Frame,
            level switch
            {
                <= 3 => Rarity.Pebble,
                <= 5 => Rarity.Shard,
                <= 7 => Rarity.Crystal,
                <= 9 => Rarity.Gem,
                _ => Rarity.Diamond
            }, 0, level, level)).ToList().AsReadOnly();

    public static ShopItem Find(string code) => Items.Concat(LevelFrames).FirstOrDefault(x => x.Code == code)
        ?? throw new ValidationException("Товар не найден.");

    private static IEnumerable<ShopItem> Build()
    {
        int[] prices = [50, 100, 200, 350, 600];
        for (int i = 0; i < prices.Length; i++)
            foreach (var (key, title) in new[] { ("crystal","Хрусталь"), ("onyx","Оникс"), ("polaris","Полярис") })
                yield return new($"{key}{i+1}", title,
                    ShopSlot.Frame, (Rarity)i, prices[i], i+1);

        string[] themes = ["Фарфор", "Кварц", "Танзанит", "Чароит", "Чёрный жемчуг", "Обсидиан"];
        for (int i = 0; i < themes.Length; i++)
        {
            var rarity = i % 2 == 0 ? Rarity.Shard : Rarity.Crystal;
            int price = rarity == Rarity.Shard ? 70 : 120;
            yield return new($"card{i+1}", themes[i], ShopSlot.Card, rarity, price, i+1);
            yield return new($"tasks{i+1}", themes[i], ShopSlot.Tasks, rarity, price, i+1);
        }
    }
}

public sealed partial class RewardService
{
    public event Action<string?>? FrameChanged;

    private static IQueryable<Project> Manageable(AppDbContext db, Guid id) =>
        db.Projects.Where(p => !p.IsHidden && (p.OwnerId == id || (p.Team != null && p.Team.OwnerId == id)));

    public async Task<ShopState> GetShopAsync()
    {
        var id = await current.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var p = await db.Profiles.SingleAsync(x => x.Id == id);
        var purchases = await db.RewardEntries.Where(e => e.ProfileId == id && e.Kind == RewardKind.Purchase)
            .OrderByDescending(e => e.CreatedAt).Select(e => new Purchase(e.ItemCode!, e.CreatedAt, -e.Vertices)).ToListAsync();
        var projects = await Manageable(db, id).OrderBy(x => x.Title)
            .Select(x => new ShopProject(x.Id, x.Title, x.CardSkin, x.TaskSkin)).ToListAsync();
        return new(id, p.Experience, p.Vertices, p.SpendingFrozen, p.AvatarFrame, purchases, projects);
    }

    public async Task BuyAsync(string code)
    {
        var id = await current.RequireUserIdAsync();
        var item = ShopCatalog.Find(code);
        if (item.Level > 0) throw new ValidationException("Эта рамка выдаётся за уровень.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db);
        var profile = await db.Profiles.SingleAsync(p => p.Id == id);
        if (profile.SpendingFrozen) throw new ValidationException("Покупки приостановлены.");
        if (await db.RewardEntries.AnyAsync(e => e.ProfileId == id && e.ItemCode == code))
            throw new ValidationException("Предмет уже в инвентаре.");
        if (profile.Vertices < item.Price) throw new ValidationException("Недостаточно вертексов.");
        // The immutable debit is also the ownership record.
        Apply(db, profile, new RewardEntry { ActorId = id, Kind = RewardKind.Purchase, ItemCode = code,
            Vertices = -item.Price, Reason = item.Description });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task EquipAsync(ShopSlot slot, string? code, Guid? projectId = null)
    {
        var id = await current.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var item = code == null ? null : ShopCatalog.Find(code);
        int minimumXp = item is { Level: > 0 } ? Rank.MinimumXp(item.Level) : 0;
        if (item != null && (item.Slot != slot || item.Level == 0 &&
            !await db.RewardEntries.AnyAsync(e => e.ProfileId == id && e.Kind == RewardKind.Purchase && e.ItemCode == code)))
            throw new ValidationException("Предмет недоступен.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var projects = Manageable(db, id).Where(p => p.Id == projectId);
        int changed = slot switch
        {
            ShopSlot.Frame when projectId == null => await db.Profiles.Where(p => p.Id == id && p.Experience >= minimumXp)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.AvatarFrame, code)),
            ShopSlot.Card => await projects.ExecuteUpdateAsync(s => s.SetProperty(p => p.CardSkin, code)),
            ShopSlot.Tasks => await projects.ExecuteUpdateAsync(s => s.SetProperty(p => p.TaskSkin, code)),
            _ => 0
        };
        if (changed == 0) throw new ValidationException("Нет доступа к изменению оформления.");
        db.Record(id, projectId ?? id, ActivityKind.AppearanceChanged, projectId,
            detail: item?.Description ?? $"Снято оформление ({slot})");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        if (slot == ShopSlot.Frame) FrameChanged?.Invoke(code);
    }
}
