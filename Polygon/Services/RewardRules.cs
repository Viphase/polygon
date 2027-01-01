using Polygon.Data;

namespace Polygon.Services;

public readonly record struct Rank(int Level, int Tier, string Name, long Earned, int Required)
{
    public int Percent => Required == 0 ? 100 : (int)(100 * Earned / Required);
    private static readonly int[] steps = [0,100,300,600,1000,1600,2500,4000,6000,10000];
    public static int MinimumXp(int level) => steps[level - 1];

    public static Rank From(long xp)
    {
        string[] names = ["Point","Vector","Facet","Sector","Spire","Apex"];
        var level = Array.FindLastIndex(steps, x => x <= Math.Max(0, xp)) + 1;
        return level == steps.Length ? new(level, 5, names[5], xp, 0)
            : new(level, level / 2, names[level / 2], xp - steps[level-1], steps[level] - steps[level-1]);
    }
}

public static class RewardRules
{
    public static readonly RewardKind[] Reviews = [RewardKind.Feedback, RewardKind.Bug, RewardKind.Testing];
    public static readonly RewardKind[] Support = [RewardKind.Support5, RewardKind.Support10, RewardKind.Support25, RewardKind.Support50];
    public static int Threshold(RewardKind kind) => kind switch
    {
        RewardKind.Support5 => 5, RewardKind.Support10 => 10,
        RewardKind.Support25 => 25, RewardKind.Support50 => 50, _ => 0
    };
    public static (int Xp, int Vertices) Amount(RewardKind kind, bool first = false) => kind switch
    {
        RewardKind.Publication => first ? (100,50) : (50,20),
        RewardKind.Update => (20,5), RewardKind.Completion => (200,100),
        RewardKind.Task or RewardKind.Testing => (30,10),
        RewardKind.Feedback => (25,10), RewardKind.Bug => (40,15),
        RewardKind.Support5 => (30,10), RewardKind.Support10 => (50,20),
        RewardKind.Support25 => (100,40), RewardKind.Support50 => (200,80),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    public static string Label(RewardKind kind) => kind switch
    {
        RewardKind.Publication => "Публикация проекта", RewardKind.Update => "Новость",
        RewardKind.Completion => "Завершение проекта", RewardKind.Task => "Задача",
        RewardKind.Feedback => "Полезный отзыв", RewardKind.Bug => "Найденная ошибка",
        RewardKind.Testing => "Тестирование", RewardKind.Adjustment => "Корректировка",
        RewardKind.Reversal => "Отмена", RewardKind.Freeze => "Заморозка расходов",
        RewardKind.Purchase => "Покупка", RewardKind.Unfreeze => "Разморозка расходов", _ => $"Поддержка от {Threshold(kind)} участников"
    };
}
