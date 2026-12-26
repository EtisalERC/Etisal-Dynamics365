using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;

namespace StorePortal.Pages.Admin;

public sealed class LoginModel(PortalSettingsStore settings, ILogger<LoginModel> log) : AdminPageModel(settings)
{
    [BindProperty, Required(ErrorMessage = "Enter the user name."), Display(Name = "User name")]
    public string UserName { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Enter the password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Settings.HasAdmin)
        {
            return RedirectToPage("/Admin/Setup");
        }
        return await AdminAuth.CurrentAdminAsync(HttpContext) is null ? Page() : RedirectToPage("/Admin/Index");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!Settings.HasAdmin)
        {
            return RedirectToPage("/Admin/Setup");
        }
        if (!ModelState.IsValid)
        {
            return Page();
        }

        switch (Settings.VerifyAdmin(UserName, Password))
        {
            case PortalSettingsStore.SignInResult.Ok:
                await AdminAuth.SignInAsync(HttpContext, Settings.AdminUser);
                return !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) && ReturnUrl.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase)
                    ? LocalRedirect(ReturnUrl)
                    : RedirectToPage("/Admin/Index");
            case PortalSettingsStore.SignInResult.Locked:
                Error = "Too many wrong passwords. Try again in 15 minutes.";
                break;
            default:
                log.LogWarning("Wrong portal admin sign-in from {Ip}", HttpContext.Connection.RemoteIpAddress);
                Error = "Wrong user name or password.";
                break;
        }
        Password = "";
        return Page();
    }
}
