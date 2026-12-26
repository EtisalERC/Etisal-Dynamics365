using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;
using StorePortal.D365;

namespace StorePortal.Pages.Admin;

/// <summary>The D365 environments: which one is active, test each connection, add, change or remove them.</summary>
public sealed class IndexModel(PortalSettingsStore settings, StorePortalClient d365) : AdminPageModel(settings)
{
    public IReadOnlyList<PortalEnvironment> Environments => Settings.Environments;

    public PortalEnvironment? Active => Settings.Active;

    /// <summary>Connection details come from appsettings / environment variables while no environment is active.</summary>
    public bool UsingServerSettings => Active is null && Settings.CurrentName is not null;

    public void OnGet()
    {
    }

    public IActionResult OnPostActivate(string id)
    {
        var env = Settings.Find(id);
        if (env is null)
        {
            return RedirectToPage();
        }
        if (!env.IsComplete)
        {
            Error = $"{env.Name} is not complete: fill in the URL, tenant ID, client ID and secret first.";
            return Page();
        }
        Settings.Activate(id);
        Notice = $"{env.Name} is now the active environment. Store users who were signed in must sign in again.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostTestAsync(string id, CancellationToken ct)
    {
        var env = Settings.Find(id);
        if (env is null)
        {
            return RedirectToPage();
        }
        Notice = await TestAsync(d365, Settings, env, ct);
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(string id)
    {
        var env = Settings.Find(id);
        if (env is not null)
        {
            Settings.DeleteEnvironment(id);
            Notice = $"{env.Name} is removed." + (env.Id == Active?.Id ? " No environment is active now: store users cannot sign in until you activate one." : "");
        }
        return RedirectToPage();
    }

    /// <summary>Runs a connection test and words the result for the administrator.</summary>
    internal static async Task<string> TestAsync(StorePortalClient d365, PortalSettingsStore settings, PortalEnvironment env, CancellationToken ct)
    {
        try
        {
            var result = await d365.TestConnectionAsync(settings.ToOptions(env), ct);
            return result == "OK"
                ? $"{env.Name}: connection works. Microsoft sign-in accepted the app and D365 answered the store portal service."
                : $"{env.Name}: {result}";
        }
        catch (PortalApiException ex)
        {
            return $"{env.Name}: connection failed. {ex.Message}";
        }
    }
}
