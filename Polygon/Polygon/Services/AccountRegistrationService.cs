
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

        if (!Regex.IsMatch(
                login,
                @"^[a-zA-Z][a-zA-Z0-9._-]{2,29}$"))
        {
            return new(false,
                "Логин должен содержать от 3 до 30 " +
                "символов, начинаться с латинской буквы " +
                "и использовать только буквы, цифры, " +
                "точку, дефис или подчёркивание.");
        }

        var user = new ApplicationUser
        {
            UserName = login,
            Email = null
        };

        IdentityResult createResult;

        // 1. Создаём аккаунт.
        try
        {
            createResult =
                await userManager.CreateAsync(user, password);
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
