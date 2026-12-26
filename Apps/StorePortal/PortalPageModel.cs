using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StorePortal.D365;

namespace StorePortal;

/// <summary>Messages a page shows at the top (see Shared/_Messages).</summary>
public interface IPortalMessages
{
    string? Error { get; }
    string? Notice { get; }
}

/// <summary>Base page for signed-in store users.</summary>
public abstract class PortalPageModel(StorePortalClient d365) : PageModel, IPortalMessages
{
    protected StorePortalClient D365 { get; } = d365;

    protected string Token => User.Token();

    /// <summary>The user's assigned warehouses.</summary>
    public List<WarehouseInfo> MyWarehouses => User.Warehouses();

    /// <summary>An error to show at the top of the page.</summary>
    public string? Error { get; set; }

    /// <summary>A success message carried over a redirect.</summary>
    [TempData]
    public string? Notice { get; set; }

    protected bool IsMine(string? warehouseId) =>
        !string.IsNullOrEmpty(warehouseId) && MyWarehouses.Any(w => string.Equals(w.WarehouseId, warehouseId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The warehouse asked for when it is one of the user's, else the first one.</summary>
    protected string PickWarehouse(string? warehouseId) =>
        IsMine(warehouseId) ? MyWarehouses.First(w => string.Equals(w.WarehouseId, warehouseId, StringComparison.OrdinalIgnoreCase)).WarehouseId
                            : MyWarehouses.FirstOrDefault()?.WarehouseId ?? "";

    /// <summary>Splits scanned text into serial numbers: one per line, or separated by commas, spaces or tabs.</summary>
    protected static List<string> SplitSerials(string? text) =>
        (text ?? "").Split(['\r', '\n', ',', ';', '\t', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
}

/// <summary>
/// Sends the user to the sign-in page when the D365 session ended, and to the password page when D365 requires a new password.
/// </summary>
public sealed class PortalSessionFilter : IAsyncPageFilter
{
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var executed = await next();

        if (executed.Exception is PortalApiException { Redirects: true } ex && !executed.ExceptionHandled)
        {
            executed.ExceptionHandled = true;

            if (ex.SessionEnded)
            {
                await PortalUser.SignOutAsync(context.HttpContext);
                executed.Result = new RedirectToPageResult("/Account/Login", new { returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString, ended = true });
            }
            else
            {
                executed.Result = new RedirectToPageResult("/Account/ChangePassword");
            }
        }
    }
}
