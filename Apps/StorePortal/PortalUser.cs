using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using StorePortal.D365;

namespace StorePortal;

/// <summary>The signed-in store user, kept in the encrypted sign-in cookie.</summary>
public static class PortalUser
{
    private const string TokenClaim = "d365_token";
    private const string WarehousesClaim = "warehouses";
    private const string MustChangeClaim = "must_change_password";
    private const string CompanyClaim = "company";
    private const string ManagerClaim = "manager_reports";
    private const string StampClaim = "connection";

    public static ClaimsPrincipal ToPrincipal(SessionInfo session, string connectionStamp)
    {
        var assigned = session.Warehouses.Select(w => new WarehouseInfo { WarehouseId = w.WarehouseId, Name = w.Name, StoreCode = w.StoreCode, Assigned = true }).ToList();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, session.UserId),
            new(ClaimTypes.Name, string.IsNullOrWhiteSpace(session.Name) ? session.UserId : session.Name),
            new(TokenClaim, session.Token),
            new(CompanyClaim, session.Company ?? ""),
            new(MustChangeClaim, session.MustChangePassword ? "1" : "0"),
            new(ManagerClaim, session.ManagerReports ? "1" : "0"),
            new(WarehousesClaim, JsonSerializer.Serialize(assigned, StorePortalClient.Json)),
            new(StampClaim, connectionStamp)
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static Task SignInAsync(HttpContext http, SessionInfo session) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            ToPrincipal(session, http.RequestServices.GetRequiredService<StorePortal.Admin.PortalSettingsStore>().ConnectionStamp),
            new AuthenticationProperties { IsPersistent = false });

    public static Task SignOutAsync(HttpContext http) =>
        http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>Which D365 connection the user signed in against.</summary>
    public static string ConnectionStamp(this ClaimsPrincipal user) => user.FindFirstValue(StampClaim) ?? "";

    public static string Token(this ClaimsPrincipal user) => user.FindFirstValue(TokenClaim) ?? "";

    public static string UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    public static string DisplayName(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Name) ?? "";

    public static string Company(this ClaimsPrincipal user) => user.FindFirstValue(CompanyClaim) ?? "";

    public static bool MustChangePassword(this ClaimsPrincipal user) => user.FindFirstValue(MustChangeClaim) == "1";

    /// <summary>D365 allows the user the sales manager reports, as of sign-in.</summary>
    public static bool CanSeeManagerReports(this ClaimsPrincipal user) => user.FindFirstValue(ManagerClaim) == "1";

    /// <summary>The warehouses an admin assigned to the user in D365, as of sign-in.</summary>
    public static List<WarehouseInfo> Warehouses(this ClaimsPrincipal user)
    {
        var json = user.FindFirstValue(WarehousesClaim);
        return string.IsNullOrEmpty(json) ? new() : JsonSerializer.Deserialize<List<WarehouseInfo>>(json, StorePortalClient.Json) ?? new();
    }
}
