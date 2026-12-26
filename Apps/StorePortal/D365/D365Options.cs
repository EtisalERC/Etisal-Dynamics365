namespace StorePortal.D365;

/// <summary>Connection to D365 Finance and Operations (section "D365" of the settings).</summary>
public sealed class D365Options
{
    /// <summary>Root URL of the D365 environment, without a trailing slash.</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>Microsoft Entra tenant (directory) ID.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>Application (client) ID of the Entra app registration that D365 knows as a user.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>Client secret of the app registration. Keep it out of appsettings.json in production.</summary>
    public string ClientSecret { get; set; } = "";

    /// <summary>Entra sign-in host. Change only for a national cloud or a local test stub.</summary>
    public string Authority { get; set; } = "https://login.microsoftonline.com";

    /// <summary>D365 legal entity.</summary>
    public string Company { get; set; } = "erc";

    public int TimeoutSeconds { get; set; } = 120;
}

/// <summary>Settings of the web app itself (section "Portal").</summary>
public sealed class PortalOptions
{
    public string Title { get; set; } = "Etisal Store Portal";

    /// <summary>How long the browser cookie lives without activity. D365 keeps its own session timeout too.</summary>
    public int SessionMinutes { get; set; } = 480;

    /// <summary>Folder for the portal's own data: admin account and D365 environments. Default: App_Data under the site.</summary>
    public string DataPath { get; set; } = "";

    /// <summary>Folder for the encryption keys (cookies and the saved D365 secret). Default: keys under DataPath.</summary>
    public string DataProtectionKeysPath { get; set; } = "";
}
