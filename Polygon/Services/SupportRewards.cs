using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;

namespace Polygon.Services;

public sealed class SupportRewards(IServiceScopeFactory scopes, ILogger<SupportRewards> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Support rewards postponed ({Type})", ex.GetType().Name);
            }
        }
    }

    public async Task ProcessAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var rewards = scope.ServiceProvider.GetRequiredService<RewardService>();
        var cutoff = DateTime.UtcNow.AddDays(-1);
        var projects = await db.Interests.Where(i => i.Supported && i.SupportedAt <= cutoff)
            .GroupBy(i => i.ProjectId).Where(g => g.Count() >= 5).Select(g => g.Key).ToListAsync(stoppingToken);
        foreach (var id in projects)
        {
            stoppingToken.ThrowIfCancellationRequested();
            await rewards.CheckSupportAsync(db, auth, id);
            db.ChangeTracker.Clear();
        }
    }
}
