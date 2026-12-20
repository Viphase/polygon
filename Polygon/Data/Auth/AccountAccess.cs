using Microsoft.AspNetCore.Identity;

namespace Polygon.Data.Auth;

// PreSignInCheck uses this gate for both password and external logins.
public sealed class AccountAccess : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        => Task.FromResult(!user.IsBlocked && !user.IsDeleted);
}
