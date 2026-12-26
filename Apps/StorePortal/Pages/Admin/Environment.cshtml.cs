using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StorePortal.Admin;
using StorePortal.D365;

namespace StorePortal.Pages.Admin;

/// <summary>Adds or changes one D365 environment.</summary>
public sealed class EnvironmentModel(PortalSettingsStore settings, StorePortalClient d365) : AdminPageModel(settings)
{
    public sealed class Input
    {
        [Required(ErrorMessage = "Give the environment a name, such as Dev, UAT or Production."), StringLength(40)]
        public string Name { get; set; } = "";

        [Display(Name = "This is production")]
        public bool IsProduction { get; set; }

        [Required(ErrorMessage = "Enter the D365 address."), Url(ErrorMessage = "Enter a full address starting with https://."), Display(Name = "D365 address")]
        public string BaseUrl { get; set; } = "";

        [Required(ErrorMessage = "Enter the tenant ID."), Display(Name = "Tenant (directory) ID")]
        public string TenantId { get; set; } = "";

        [Required(ErrorMessage = "Enter the client ID."), Display(Name = "Client (application) ID")]
        public string ClientId { get; set; } = "";

        [DataType(DataType.Password), Display(Name = "Client secret")]
        public string? ClientSecret { get; set; }

        [Required(ErrorMessage = "Enter the company."), StringLength(4), Display(Name = "Company (legal entity)")]
        public string Company { get; set; } = "erc";

        [Display(Name = "Microsoft sign-in address")]
        public string Authority { get; set; } = "https://login.microsoftonline.com";

        [Range(30, 600), Display(Name = "Timeout (seconds)")]
        public int TimeoutSeconds { get; set; } = 120;
    }

    [BindProperty(SupportsGet = true)]
    public string? Id { get; set; }

    [BindProperty]
    public Input Form { get; set; } = new();

    public bool IsNew => string.IsNullOrEmpty(Id);

    public bool HasSecret { get; private set; }

    public bool IsActive => !IsNew && Settings.Active?.Id == Id;

    public IActionResult OnGet()
    {
        if (!IsNew)
        {
            var env = Settings.Find(Id!);
            if (env is null)
            {
                return RedirectToPage("/Admin/Index");
            }
            Form = new Input
            {
                Name = env.Name, IsProduction = env.IsProduction, BaseUrl = env.BaseUrl, TenantId = env.TenantId,
                ClientId = env.ClientId, Company = env.Company, Authority = env.Authority, TimeoutSeconds = env.TimeoutSeconds
            };
            HasSecret = env.HasSecret;
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => SaveAsync(test: false, ct);

    public Task<IActionResult> OnPostTestAsync(CancellationToken ct) => SaveAsync(test: true, ct);

    private async Task<IActionResult> SaveAsync(bool test, CancellationToken ct)
    {
        var existing = IsNew ? null : Settings.Find(Id!);
        HasSecret = existing?.HasSecret ?? false;

        if (!IsNew && existing is null)
        {
            return RedirectToPage("/Admin/Index");
        }
        if (string.IsNullOrWhiteSpace(Form.ClientSecret) && !HasSecret)
        {
            ModelState.AddModelError("Form.ClientSecret", "Enter the client secret.");
        }
        if (Settings.Environments.Any(e => e.Id != Id && string.Equals(e.Name.Trim(), Form.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            ModelState.AddModelError("Form.Name", "Another environment has this name.");
        }
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var env = new PortalEnvironment
        {
            Id = existing?.Id ?? Guid.NewGuid().ToString("N"),
            Name = Form.Name.Trim(),
            IsProduction = Form.IsProduction,
            BaseUrl = Form.BaseUrl.Trim().TrimEnd('/'),
            TenantId = Form.TenantId.Trim(),
            ClientId = Form.ClientId.Trim(),
            Company = Form.Company.Trim().ToLowerInvariant(),
            Authority = string.IsNullOrWhiteSpace(Form.Authority) ? "https://login.microsoftonline.com" : Form.Authority.Trim().TrimEnd('/'),
            TimeoutSeconds = Form.TimeoutSeconds
        };
        Settings.SaveEnvironment(env, Form.ClientSecret);

        var saved = Settings.Find(env.Id)!;
        Notice = test
            ? await IndexModel.TestAsync(d365, Settings, saved, ct)
            : $"{saved.Name} is saved." + (Settings.Active?.Id == saved.Id ? " It is the active environment: store users who were signed in must sign in again if the address or company changed." : "");
        return RedirectToPage("/Admin/Index");
    }
}
