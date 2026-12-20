
using Microsoft.AspNetCore.Identity;

namespace Polygon.Data.Auth;

public class ApplicationUser : IdentityUser<Guid>
{
    public bool IsBlocked { get; set; }
    public bool IsDeleted { get; set; }

    public ApplicationUser()
    {
        Id = Guid.NewGuid();
    }
}
