using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;

namespace Polygon.Services;

public static class AccountLinks
{
    public static string Login(NavigationManager navigation) =>
        WithReturn("/account/login", new Uri(navigation.Uri).PathAndQuery);

    public static string Destination(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && RedirectHttpResult.IsLocalUrl(returnUrl)
            ? returnUrl : "/projects";

    public static string WithReturn(string path, string? returnUrl) =>
        string.IsNullOrEmpty(returnUrl) ? path :
            QueryHelpers.AddQueryString(path, "returnUrl", Destination(returnUrl));
}
