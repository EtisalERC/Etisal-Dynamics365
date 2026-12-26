using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;

namespace StorePortal.Pages.Admin;

/// <summary>Creates the first portal administrator. Needs the one-time code the portal writes on the server.</summary>
public sealed class SetupModel(PortalSettingsStore settings, ILogger<SetupModel> log) : AdminPageModel(settings)
{
    [BindProperty, Required(ErrorMessage = "Enter the setup code."), Display(Name = "Setup code")]
    public string SetupCode { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Enter a user name."), Display(Name = "Administrator user name")]
    public string UserName { get; set; } = "admin";

    [BindProperty, Required(ErrorMessage = "Enter a password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty, DataType(DataType.Password), Display(Name = "Password again"), Compare(nameof(Password), ErrorMessage = "The two passwords are not the same.")]
    public string ConfirmPassword { get; set; } = "";

    public string CodeFile => Settings.SetupCodeFile;

    public IActionResult OnGet() => Settings.HasAdmin ? RedirectToPage("/Admin/Login") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (Settings.HasAdmin)
        {
            return RedirectToPage("/Admin/Login");
        }
        if (!ModelState.IsValid)
        {
            return Page();
        }
        if (CheckPassword(Password, UserName) is { } problem)
        {
            Error = problem;
            return Page();
        }
        if (!Settings.CreateAdmin(SetupCode, UserName, Password))
        {
            log.LogWarning("Wrong portal admin setup code entered from {Ip}", HttpContext.Connection.RemoteIpAddress);
            Error = "The setup code is wrong.";
            return Page();
        }

        await AdminAuth.SignInAsync(HttpContext, UserName.Trim());
        Notice = "The administrator is created. Now add the D365 environments.";
        return RedirectToPage("/Admin/Index");
    }
}
