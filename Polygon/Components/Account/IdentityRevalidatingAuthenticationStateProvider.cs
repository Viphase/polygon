
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Polygon.Data.Auth;

namespace Polygon.Components.Account;

internal sealed class IdentityRevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    // Отзываем доступ и в открытых вкладках.
    protected override TimeSpan RevalidationInterval =>
        TimeSpan.FromSeconds(20);

    protected override async Task<bool>
        ValidateAuthenticationStateAsync(
            AuthenticationState authenticationState,
            CancellationToken cancellationToken)
    {
        await using var scope =
            scopeFactory.CreateAsyncScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        // Проверяем, существует ли пользователь.
        var user = await userManager.GetUserAsync(
            authenticationState.User);

        if (user is null || user.IsBlocked || user.IsDeleted)
        {
            return false;
        }

        if (!userManager.SupportsUserSecurityStamp)
        {
            return true;
        }

        // Сравниваем security stamp пользователя
        // с тем, который был в сессии.
        string? principalStamp = authenticationState.User
            .FindFirst(
                userManager.Options.ClaimsIdentity
                    .SecurityStampClaimType)
            ?.Value;

        string currentStamp =
            await userManager.GetSecurityStampAsync(user);

        return principalStamp == currentStamp;
    }
}
