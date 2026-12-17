using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using StorePortal;
using StorePortal.D365;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<D365Options>(builder.Configuration.GetSection("D365"));
builder.Services.Configure<PortalOptions>(builder.Configuration.GetSection("Portal"));

var d365 = builder.Configuration.GetSection("D365").Get<D365Options>() ?? new D365Options();
var portal = builder.Configuration.GetSection("Portal").Get<PortalOptions>() ?? new PortalOptions();

builder.Services.AddHttpClient("entra");
builder.Services.AddSingleton<EntraTokenProvider>();
builder.Services.AddHttpClient<StorePortalClient>(c => c.Timeout = TimeSpan.FromSeconds(Math.Max(30, d365.TimeoutSeconds)));

// Keys that encrypt the sign-in cookie. On IIS, keep them in a folder so an app pool recycle does not sign everyone out.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("EtisalStorePortal");
if (!string.IsNullOrWhiteSpace(portal.DataProtectionKeysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(portal.DataProtectionKeysPath));
}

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
    });

builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services
    .AddRazorPages(o =>
    {
        o.Conventions.AllowAnonymousToPage("/Account/Login");
        o.Conventions.AllowAnonymousToPage("/Error");
    })
    .AddMvcOptions(o => o.Filters.Add(new PortalSessionFilter()));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// A user who must choose a new password can only reach the account pages until they do.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (context.User.Identity?.IsAuthenticated == true
        && context.User.MustChangePassword()
        && !path.StartsWithSegments("/Account")
        && !path.StartsWithSegments("/css") && !path.StartsWithSegments("/js"))
    {
        context.Response.Redirect(context.Request.PathBase + "/Account/ChangePassword");
        return;
    }
    await next();
});

app.MapRazorPages();

app.Run();
