using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;

namespace StorePortal.Pages.Admin;

public sealed class LogoutModel(PortalSettingsStore settings) : AdminPageModel(settings)
{
    public IActionResult OnGet() => RedirectToPage("/Admin/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await AdminAuth.SignOutAsync(HttpContext);
        return RedirectToPage("/Admin/Login");
    }
}
