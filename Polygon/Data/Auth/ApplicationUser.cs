
using Microsoft.AspNetCore.Identity;

namespace Polygon.Data.Auth;

public class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.NewGuid();
    }
}
