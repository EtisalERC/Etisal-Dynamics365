using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StorePortal.Admin;

namespace StorePortal.Pages.Admin;

/// <summary>Base page of the portal administration (environments and the admin account).</summary>
public abstract class AdminPageModel(PortalSettingsStore settings) : PageModel, IPortalMessages
{
    protected PortalSettingsStore Settings { get; } = settings;

    public string? Error { get; set; }

    [TempData]
    public string? Notice { get; set; }

    /// <summary>Admin passwords: at least 10 characters with letters and digits.</summary>
    protected static string? CheckPassword(string password, string user)
    {
        if (password.Length < 10)
        {
            return "The password must have at least 10 characters.";
        }
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return "The password must contain letters and digits.";
        }
        if (!string.IsNullOrEmpty(user) && password.Contains(user, StringComparison.OrdinalIgnoreCase))
        {
            return "The password must not contain the user name.";
        }
        return null;
    }
}
