
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;

namespace Polygon.Services;

public sealed record RegistrationResult(
    bool Succeeded,
    string? ErrorMessage = null);

public sealed class AccountRegistrationService(
    UserManager<ApplicationUser> userManager,
    IDbContextFactory<AppDbContext> dbFactory,
    ILogger<AccountRegistrationService> logger)
{
    public async Task<RegistrationResult> RegisterAsync(
        string displayName,
        string login,
        string password)
    {
        displayName = displayName.Trim();
        login = login.Trim();

        // Повторная проверка на сервере.
        if (displayName.Length is < 2 or > 100)
        {
            return new(false,
                "Имя должно содержать от 2 до 100 символов.");
        }

        bool emailLogin = login.Contains('@');
        if (emailLogin)
        {
            if (login.Length > 254 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(login))
                return new(false, "Проверьте адрес электронной почты.");
        }
        else if (!Regex.IsMatch(login, @"^[a-zA-Z][a-zA-Z0-9._-]{2,29}$"))
        {
            return new(false, "Введите email или логин из 3–30 символов, начиная с латинской буквы.");
        }

        var user = new ApplicationUser { UserName = login, Email = emailLogin ? login : null };
        return await CreateAsync(user, displayName, password, null);
    }

    public Task<RegistrationResult> RegisterGoogleAsync(ExternalLoginInfo info)
    {
        var user = new ApplicationUser
        {
            UserName = "google-" + Guid.NewGuid().ToString("N"),
            Email = info.Principal.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
        };
        var name = info.Principal.Identity?.Name?.Trim();
        if (name is null || name.Length is < 2 or > 100) name = "Участник Polygon";
        return CreateAsync(user, name, null, info);
    }

    private async Task<RegistrationResult> CreateAsync(
        ApplicationUser user, string displayName, string? password, ExternalLoginInfo? external)
    {
        IdentityResult createResult;

        // 1. Создаём аккаунт.
        try
        {
            createResult = password is null
                ? await userManager.CreateAsync(user)
                : await userManager.CreateAsync(user, password);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Ошибка создания аккаунта");

            return new(false,
                "Не удалось создать аккаунт.");
        }

        if (!createResult.Succeeded)
        {
            bool duplicate = createResult.Errors.Any(e =>
                e.Code is "DuplicateUserName");

            return new(false, duplicate
                ? "Этот логин уже занят."
                : "Не удалось создать аккаунт. " +
                  "Проверьте пароль и логин.");
        }

        // 2. Назначаем Student и создаём профиль.
        try
        {
            if (external is not null)
            {
                var linked = await userManager.AddLoginAsync(user, external);
                if (!linked.Succeeded)
                    throw new InvalidOperationException("Не удалось привязать вход через Google.");
            }

            var roleResult = await userManager.AddToRoleAsync(
                user, AuthRoleSeeder.StudentRole);

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Не удалось назначить роль Student.");
            }

            await using var db =
                await dbFactory.CreateDbContextAsync();

            var profile = new Profile
            {
                Id = user.Id,
                DisplayName = displayName
            };

            db.Profiles.Add(profile);
            await db.SaveChangesAsync();

            return new(true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Ошибка регистрации профиля {UserId}",
                user.Id);

            // Компенсирующее действие.
            try
            {
                var deleteResult =
                    await userManager.DeleteAsync(user);

                if (!deleteResult.Succeeded)
                {
                    logger.LogCritical(
                        "Не удалось удалить незавершённый " +
                        "аккаунт {UserId}",
                        user.Id);
                }
            }
            catch (Exception deleteException)
            {
                logger.LogCritical(
                    deleteException,
                    "Ошибка отката аккаунта {UserId}",
                    user.Id);
            }

            return new(false,
                "Не удалось завершить регистрацию.");
        }
    }
}
