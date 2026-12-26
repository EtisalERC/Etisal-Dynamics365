using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using StorePortal;
using StorePortal.Admin;
using StorePortal.D365;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<D365Options>(builder.Configuration.GetSection("D365"));
builder.Services.Configure<PortalOptions>(builder.Configuration.GetSection("Portal"));

var portal = builder.Configuration.GetSection("Portal").Get<PortalOptions>() ?? new PortalOptions();

// The portal's own data (admin account, D365 environments, encryption keys) lives outside the web root.
var dataFolder = string.IsNullOrWhiteSpace(portal.DataPath)
    ? Path.Combine(builder.Environment.ContentRootPath, "App_Data")
    : portal.DataPath;
var keysFolder = string.IsNullOrWhiteSpace(portal.DataProtectionKeysPath)
    ? Path.Combine(dataFolder, "keys")
    : portal.DataProtectionKeysPath;

// These keys encrypt the sign-in cookies and the saved D365 client secret: keep them with the settings.
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("EtisalStorePortal")
    .PersistKeysToFileSystem(new DirectoryInfo(keysFolder));
if (OperatingSystem.IsWindows())
{
    // The key files themselves are encrypted with Windows DPAPI: only this server can read them.
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

builder.Services.AddSingleton(sp => new PortalSettingsStore(
    dataFolder,
    sp.GetRequiredService<IDataProtectionProvider>(),
    sp.GetRequiredService<IOptions<D365Options>>(),
    sp.GetRequiredService<ILogger<PortalSettingsStore>>()));

builder.Services.AddHttpClient("entra", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<EntraTokenProvider>();
// The timeout is applied per call from the active environment's settings.
builder.Services.AddHttpClient<StorePortalClient>(c => c.Timeout = Timeout.InfiniteTimeSpan);

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/Login";
        o.Cookie.Name = "EtisalStorePortal";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromMinutes(Math.Max(5, portal.SessionMinutes));
        o.SlidingExpiration = true;
    })
    // The portal administrator has a separate sign-in that does not depend on D365.
    .AddCookie(AdminAuth.Scheme, o =>
    {
        o.LoginPath = "/Admin/Login";
        o.LogoutPath = "/Admin/Logout";
        o.AccessDeniedPath = "/Admin/Login";
        o.Cookie.Name = "EtisalStorePortalAdmin";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        o.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    o.AddPolicy(AdminAuth.Policy, p => p.AddAuthenticationSchemes(AdminAuth.Scheme).RequireAuthenticatedUser().RequireClaim(AdminAuth.RoleClaim, "admin"));
});

builder.Services
    .AddRazorPages(o =>
    {
        o.Conventions.AllowAnonymousToPage("/Account/Login");
        o.Conventions.AllowAnonymousToPage("/Error");
        o.Conventions.AuthorizeFolder("/Admin", AdminAuth.Policy);
        o.Conventions.AllowAnonymousToPage("/Admin/Login");
        o.Conventions.AllowAnonymousToPage("/Admin/Setup");
    })
    .AddMvcOptions(o => o.Filters.Add(new PortalSessionFilter()));

var app = builder.Build();

// Create the settings store now, so a first start writes the admin setup code file right away.
app.Services.GetRequiredService<PortalSettingsStore>();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();

// Store users signed in before the administrator switched environment are signed out,
// so nobody keeps working against the wrong D365.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true && !context.Request.Path.StartsWithSegments("/Admin"))
    {
        var store = context.RequestServices.GetRequiredService<PortalSettingsStore>();
        if (context.User.ConnectionStamp() != store.ConnectionStamp)
        {
            await PortalUser.SignOutAsync(context);
            context.Response.Redirect(context.Request.PathBase + "/Account/Login?ended=true");
            return;
        }
    }
    await next();
});

app.UseAuthorization();

// A user who must choose a new password can only reach the account pages until they do.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (context.User.Identity?.IsAuthenticated == true
        && context.User.MustChangePassword()
        && !path.StartsWithSegments("/Account")
        && !path.StartsWithSegments("/Admin")
        && !path.StartsWithSegments("/css") && !path.StartsWithSegments("/js"))
    {
        context.Response.Redirect(context.Request.PathBase + "/Account/ChangePassword");
        return;
    }
    await next();
});

app.MapRazorPages();

app.Run();
