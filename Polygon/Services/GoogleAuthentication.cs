using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;
using Polygon.Data.Auth;

namespace Polygon.Services;

public static class GoogleAuthentication
{
    private const string Scheme = GoogleDefaults.AuthenticationScheme;
    private const string ErrorPage = "/account/login?googleError=true";

    public static void AddPolygonGoogle(this AuthenticationBuilder builder, IConfiguration configuration)
    {
        var clientId = configuration["Authentication:Google:ClientId"];
        var clientSecret = configuration["Authentication:Google:ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            return;

        builder.AddGoogle(options =>
        {
            options.ClientId = clientId;
            options.ClientSecret = clientSecret;
            options.SignInScheme = IdentityConstants.ExternalScheme;
            options.Events.OnRemoteFailure = context =>
            {
                context.HandleResponse();
                context.Response.Redirect(ErrorPage);
                return Task.CompletedTask;
            };
        });
    }

    public static void MapPolygonGoogle(this WebApplication app)
    {
        app.MapPost("/account/google", async (HttpContext http, IAntiforgery antiforgery,
            IAuthenticationSchemeProvider schemes, SignInManager<ApplicationUser> signIn) =>
        {
            if (await schemes.GetSchemeAsync(Scheme) is null) return Results.NotFound();
            if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();

            var callback = AccountLinks.WithReturn("/account/google/complete", http.Request.Query["returnUrl"]);
            var properties = signIn.ConfigureExternalAuthenticationProperties(Scheme, callback);
            return Results.Challenge(properties, [Scheme]);
        });

        app.MapGet("/account/google/complete", CompleteAsync);
    }

    private static async Task<IResult> CompleteAsync(HttpContext http, string? returnUrl,
        SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
        AccountRegistrationService registration)
    {
        var info = await signIn.GetExternalLoginInfoAsync();
        await http.SignOutAsync(IdentityConstants.ExternalScheme);
        if (info?.LoginProvider != Scheme) return Results.LocalRedirect(ErrorPage);

        // Only a stored provider key identifies a returning account. Local emails can be unverified.
        var existing = await users.FindByLoginAsync(Scheme, info.ProviderKey);
        if (existing is null)
        {
            var created = await registration.RegisterGoogleAsync(info);
            if (!created.Succeeded) return Results.LocalRedirect(ErrorPage);
        }

        var result = await signIn.ExternalLoginSignInAsync(Scheme, info.ProviderKey, isPersistent: false);
        return Results.LocalRedirect(result.Succeeded ? AccountLinks.Destination(returnUrl) : ErrorPage);
    }
}
