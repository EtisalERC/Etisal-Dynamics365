using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Account;

public sealed class LoginModel(StorePortalClient d365, ILogger<LoginModel> log) : PortalPageModel(d365)
{
    [BindProperty, Required(ErrorMessage = "Enter your user name."), Display(Name = "User name")]
    public string UserId { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool Ended { get; set; }

    public void OnGet()
    {
        if (Ended)
        {
            Error = "Your session has ended. Sign in again.";
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var session = await D365.LoginAsync(UserId.Trim(), Password, ct);
            await PortalUser.SignInAsync(HttpContext, session);

            if (session.MustChangePassword)
            {
                return RedirectToPage("/Account/ChangePassword");
            }

            return !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl) : RedirectToPage("/Index");
        }
        catch (PortalApiException ex)
        {
            log.LogInformation("Sign-in refused for {User}: {Code}", UserId, ex.Code);
            Error = ex.Message;
            Password = "";
            return Page();
        }
    }
}
