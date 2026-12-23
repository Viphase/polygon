
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services.Projects;

namespace Polygon.Services;

public sealed record RegistrationResult(
    bool Succeeded,
    string? ErrorMessage = null);

public sealed class AccountRegistrationService(
    UserManager<ApplicationUser> userManager,
    IDbContextFactory<AppDbContext> dbFactory,
    ILogger<AccountRegistrationService> logger)
{
    public const string LoginPattern = @"^[a-zA-Z][a-zA-Z0-9._-]{2,29}\z";
    public const string LoginHint = "От 3 до 30 символов. Начните с латинской буквы, дальше можно добавить цифры, точку, дефис или подчёркивание.";
    public const int MinimumPasswordLength = 8;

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

        if (!Regex.IsMatch(login, LoginPattern))
            return new(false, LoginHint);

        if (!ProjectText.IsAllowed(displayName) || !ProjectText.IsAllowed(login))
            return new(false, ProjectText.LanguageError);

        var user = new ApplicationUser { UserName = login };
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
        if (name is null || name.Length is < 2 or > 100 || !ProjectText.IsAllowed(name)) name = "Участник Polygon";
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
            db.Record(user.Id, user.Id, ActivityKind.AccountCreated);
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
