
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Polygon.Services;

public sealed class CurrentAccountService(
    AuthenticationStateProvider authenticationStateProvider)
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

        return userId;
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
