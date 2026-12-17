using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Account;

public sealed class ChangePasswordModel(StorePortalClient d365) : PortalPageModel(d365)
{
    [BindProperty, Required(ErrorMessage = "Enter your current password."), DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Enter a new password."), DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [BindProperty, DataType(DataType.Password), Display(Name = "New password again"), Compare(nameof(NewPassword), ErrorMessage = "The two new passwords are not the same.")]
    public string ConfirmPassword { get; set; } = "";

    public bool MustChange => User.MustChangePassword();

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            // D365 checks the rules (length, letters and digits, not the user name) and ends the other sessions.
            var session = await D365.ChangePasswordAsync(Token, CurrentPassword, NewPassword, ct);
            await PortalUser.SignInAsync(HttpContext, session);
            Notice = "Your password is changed.";
            return RedirectToPage("/Index");
        }
        catch (PortalApiException ex) when (ex.Code != "AUTH")
        {
            Error = ex.Message;
            return Page();
        }
    }
}
