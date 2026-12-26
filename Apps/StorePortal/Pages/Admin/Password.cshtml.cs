using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;

namespace StorePortal.Pages.Admin;

public sealed class PasswordModel(PortalSettingsStore settings) : AdminPageModel(settings)
{
    [BindProperty, Required(ErrorMessage = "Enter your current password."), DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Enter a new password."), DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [BindProperty, DataType(DataType.Password), Display(Name = "New password again"), Compare(nameof(NewPassword), ErrorMessage = "The two new passwords are not the same.")]
    public string ConfirmPassword { get; set; } = "";

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }
        if (Settings.VerifyAdmin(Settings.AdminUser, CurrentPassword) != PortalSettingsStore.SignInResult.Ok)
        {
            Error = "The current password is wrong.";
            return Page();
        }
        if (CheckPassword(NewPassword, Settings.AdminUser) is { } problem)
        {
            Error = problem;
            return Page();
        }
        Settings.SetAdminPassword(Settings.AdminUser, NewPassword);
        Notice = "The administrator password is changed.";
        return RedirectToPage("/Admin/Index");
    }
}
