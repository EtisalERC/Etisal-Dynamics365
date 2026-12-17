using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Account;

public sealed class LogoutModel(StorePortalClient d365, ILogger<LogoutModel> log) : PortalPageModel(d365)
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await D365.LogoutAsync(Token, ct);
        }
        catch (PortalApiException ex)
        {
            // The D365 session may already be gone; sign out here anyway.
            log.LogInformation("Logout in D365 failed: {Code}", ex.Code);
        }

        await PortalUser.SignOutAsync(HttpContext);
        return RedirectToPage("/Account/Login");
    }
}
