using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace StorePortal.Admin;

/// <summary>Sign-in of the portal administrator (separate from the store users, who sign in against D365).</summary>
public static class AdminAuth
{
    public const string Scheme = "PortalAdmin";
    public const string Policy = "PortalAdmin";
    public const string RoleClaim = "portal_role";

    public static Task SignInAsync(HttpContext http, string user)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, user), new Claim(RoleClaim, "admin")], Scheme);
        return http.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = false });
    }

    public static Task SignOutAsync(HttpContext http) => http.SignOutAsync(Scheme);

    /// <summary>Whether the request carries a valid administrator cookie.</summary>
    public static async Task<string?> CurrentAdminAsync(HttpContext http)
    {
        var result = await http.AuthenticateAsync(Scheme);
        return result.Succeeded ? result.Principal?.Identity?.Name : null;
    }
}
