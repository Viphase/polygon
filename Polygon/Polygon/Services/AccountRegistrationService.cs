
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
        string email,
        string password)
    {
        // Убираем пробелы по краям.
        displayName = displayName.Trim();
        email = email.Trim();

        // Создаём объект пользователя Identity.
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email
        };

        IdentityResult createResult;

        try
        {
            // Identity проверяет данные, хеширует пароль
            // и записывает пользователя в polygon_auth.
            createResult = await userManager.CreateAsync(
                user,
                password);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Ошибка создания пользователя Identity");

            return new RegistrationResult(
                false,
                "Не удалось создать аккаунт. Попробуйте позже.");
        }

        if (!createResult.Succeeded)
        {
            // Не раскрываем пользователю технические
            // подробности работы Identity.
            bool duplicate = createResult.Errors.Any(e =>
                e.Code == "DuplicateEmail" ||
                e.Code == "DuplicateUserName");

            if (duplicate)
            {
                return new RegistrationResult(
                    false,
                    "Не удалось зарегистрировать этот адрес. " +
                    "Проверьте его или используйте другой.");
            }

            return new RegistrationResult(
                false,
                "Не удалось создать аккаунт. " +
                "Проверьте правильность введённых данных.");
        }

        // Аккаунт уже создан в polygon_auth.
        // Теперь назначаем роль и создаём профиль.
        try
        {
            IdentityResult roleResult =
                await userManager.AddToRoleAsync(
                    user,
                    AuthRoleSeeder.StudentRole);

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Не удалось назначить роль Student.");
            }

            // Создаём отдельный контекст polygon_main.
            await using var db =
                await dbFactory.CreateDbContextAsync();

            // ID профиля совпадает с ID аккаунта.
            var profile = new Profile
            {
                Id = user.Id,
                DisplayName = displayName
            };

            db.Profiles.Add(profile);

            await db.SaveChangesAsync();

            // Аккаунт и профиль успешно созданы.
            return new RegistrationResult(true);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Ошибка создания профиля для пользователя {UserId}",
                user.Id);

            // Пробуем отменить создание аккаунта,
            // чтобы не оставить его без профиля.
            await TryDeleteUserAsync(user);

            return new RegistrationResult(
                false,
                "Не удалось завершить регистрацию. " +
                "Попробуйте позже.");
        }
    }

    private async Task TryDeleteUserAsync(
        ApplicationUser user)
    {
        try
        {
            IdentityResult result =
                await userManager.DeleteAsync(user);

            if (!result.Succeeded)
            {
                logger.LogCritical(
                    "Не удалось откатить регистрацию {UserId}",
                    user.Id);
            }
        }
        catch (Exception ex)
        {
            logger.LogCritical(
                ex,
                "Ошибка отката регистрации {UserId}",
                user.Id);
        }
    }
}
