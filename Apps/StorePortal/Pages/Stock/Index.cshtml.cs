using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Stock;

public sealed class IndexModel(StorePortalClient d365) : PortalPageModel(d365)
{
    [BindProperty(SupportsGet = true)]
    public string? WarehouseId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    /// <summary>Hide items with nothing on hand.</summary>
    [BindProperty(SupportsGet = true)]
    public bool InStockOnly { get; set; } = true;

    public List<StockRow> Rows { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        WarehouseId = PickWarehouse(WarehouseId);
        if (string.IsNullOrEmpty(WarehouseId))
        {
            return;
        }

        // An unchecked box sends nothing, so read the flag only when the form was submitted.
        if (Request.Query.ContainsKey("search") && !Request.Query.ContainsKey("inStockOnly"))
        {
            InStockOnly = false;
        }

        try
        {
            Rows = await D365.GetStockAsync(Token, WarehouseId, Search, InStockOnly, 500, ct);
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }
    }
}
