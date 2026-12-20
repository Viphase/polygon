
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Polygon.Data.Auth;

public class AuthDbContext(
    DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<
        ApplicationUser,
        IdentityRole<Guid>,
        Guid>(options)
{
    public DbSet<AdminEvent> AccountEvents => Set<AdminEvent>();
}
