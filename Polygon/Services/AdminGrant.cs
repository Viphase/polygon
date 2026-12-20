using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;

namespace Polygon.Services;

internal static class AdminGrant
{
    public static async Task RunAsync(IServiceProvider services, string login)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71809421)");
        var user = await manager.FindByNameAsync(login);
        if (user is null || user.IsDeleted || user.IsBlocked)
            throw new InvalidOperationException("Активная учётная запись не найдена.");
        await using var main = await services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        if (!await main.Profiles.AnyAsync(p => p.Id == user.Id))
            throw new InvalidOperationException("У аккаунта нет профиля.");
        if (!await manager.IsInRoleAsync(user, AuthRoleSeeder.AdministratorRole))
        {
            db.AccountEvents.Add(new AdminEvent { TargetId = user.Id, Action = nameof(AdminAction.GrantAdmin) });
            if (!(await manager.AddToRoleAsync(user, AuthRoleSeeder.AdministratorRole)).Succeeded ||
                !(await manager.UpdateSecurityStampAsync(user)).Succeeded)
                throw new InvalidOperationException("Не удалось выдать роль.");
        }
        await tx.CommitAsync();
        Console.WriteLine("Administrator confirmed. Sign in again.");
    }
}
