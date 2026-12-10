
using Microsoft.AspNetCore.Identity;

namespace Polygon.Data.Auth;

public static class AuthRoleSeeder
{
    public const string StudentRole = "Student";
    public const string ModeratorRole = "Moderator";
    public const string AdministratorRole = "Administrator";

    public static async Task SeedAsync(
        IServiceProvider services)
    {
        await using var scope =
            services.CreateAsyncScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        string[] roles =
        [
            StudentRole,
            ModeratorRole,
            AdministratorRole
        ];

        foreach (string roleName in roles)
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(
                new IdentityRole<Guid>(roleName));

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Не удалось создать роль {roleName}.");
            }
        }
    }
}
