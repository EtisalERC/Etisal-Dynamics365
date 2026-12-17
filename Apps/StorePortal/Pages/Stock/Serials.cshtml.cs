using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Stock;

public sealed class SerialsModel(StorePortalClient d365) : PortalPageModel(d365)
{
    [BindProperty(SupportsGet = true)]
    public string? WarehouseId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string ItemId { get; set; } = "";

    public List<SerialRow> Rows { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        WarehouseId = PickWarehouse(WarehouseId);

        if (string.IsNullOrWhiteSpace(ItemId) || string.IsNullOrEmpty(WarehouseId))
        {
            Error = "Choose an item first.";
            return;
        }

        try
        {
            Rows = await D365.GetSerialsAsync(Token, WarehouseId, ItemId, ct);
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }
    }
}
