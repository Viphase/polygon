
using Microsoft.AspNetCore.Identity;

namespace Polygon.Data.Auth;

public static class AuthRoleSeeder
{
    public const string StudentRole = "Student";

    public static async Task SeedAsync(
        IServiceProvider services)
    {
        await using var scope =
            services.CreateAsyncScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<
                RoleManager<IdentityRole<Guid>>>();

        // Проверяем, существует ли роль Student.
        bool roleExists = await roleManager
            .RoleExistsAsync(StudentRole);

        if (roleExists)
        {
            return;
        }

        // Создаём роль Student.
        var result = await roleManager.CreateAsync(
            new IdentityRole<Guid>(StudentRole));

        if (!result.Succeeded)
        {
            string errors = string.Join(
                "; ",
                result.Errors.Select(e => e.Description));

            throw new InvalidOperationException(
                $"Не удалось создать роль Student: {errors}");
        }
    }
}
