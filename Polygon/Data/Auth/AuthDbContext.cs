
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
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AdminEvent>().Ignore(e => e.ProjectId).Ignore(e => e.Detail);
    }

    public DbSet<AdminEvent> AccountEvents => Set<AdminEvent>();
}
