using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using StorePortal.D365;

namespace StorePortal.Reports;

/// <summary>
/// Base of the sales manager pages. D365 checks the permission and the warehouses on every call;
/// this check only keeps other users away from pages they cannot use.
/// </summary>
public abstract class ReportPageModel(StorePortalClient d365) : PortalPageModel(d365)
{
    /// <summary>One of the user's warehouses; empty for all of them.</summary>
    [BindProperty(SupportsGet = true)]
    public string? WarehouseId { get; set; }

    public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        if (!User.CanSeeManagerReports())
        {
            context.Result = RedirectToPage("/Index");
            return;
        }
        WarehouseId = IsMine(WarehouseId) ? WarehouseId : null;
    }

    protected Task<List<ReportRow>> RowsAsync(string report, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        D365.GetManagerReportAsync<List<ReportRow>>(Token, report, WarehouseId, from, to, ct);
}
