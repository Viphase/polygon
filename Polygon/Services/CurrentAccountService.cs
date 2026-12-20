
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Polygon.Data.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace Polygon.Services;

public sealed class CurrentAccountService(
    AuthenticationStateProvider authenticationStateProvider, IServiceScopeFactory scopes)
{
    // Получаем ID авторизованного пользователя.
    public async Task<Guid?> GetUserIdAsync()
    {
        var authenticationState =
            await authenticationStateProvider
                .GetAuthenticationStateAsync();

        var user = authenticationState.User;

        // Если ученик не вошёл в аккаунт.
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        // Identity хранит GUID пользователя
        // в стандартном claim NameIdentifier.
        string? idText = user.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(idText, out Guid userId))
        {
            return null;
        }

        // A Blazor circuit may still hold claims from before a suspension.
        await using var scope = scopes.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stamp = user.FindFirstValue(manager.Options.ClaimsIdentity.SecurityStampClaimType);
        var current = await manager.GetUserAsync(user);
        return current is { IsBlocked: false, IsDeleted: false } &&
            stamp != null && stamp == current.SecurityStamp ? userId : null;
    }

    // Используем для действий,
    // требующих обязательной авторизации.
    public async Task<Guid> RequireUserIdAsync()
    {
        Guid? userId = await GetUserIdAsync();

        if (userId is null)
        {
            throw new UnauthorizedAccessException(
                "Для выполнения действия необходимо войти " +
                "в аккаунт Polygon.");
        }

        return userId.Value;
    }
}
