using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Transfers;

public sealed class IndexModel(StorePortalClient d365) : PortalPageModel(d365)
{
    /// <summary>incoming, outgoing or all.</summary>
    [BindProperty(SupportsGet = true)]
    public string Direction { get; set; } = "incoming";

    /// <summary>Blank: all of the user's warehouses.</summary>
    [BindProperty(SupportsGet = true)]
    public string? WarehouseId { get; set; }

    /// <summary>open, all, created, shipped or received.</summary>
    [BindProperty(SupportsGet = true)]
    public string Status { get; set; } = "open";

    public List<TransferSummary> Transfers { get; private set; } = new();

    public static readonly string[] Statuses = ["open", "created", "shipped", "received", "all"];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Direction = Direction is "incoming" or "outgoing" or "all" ? Direction : "incoming";
        Status = Statuses.Contains(Status) ? Status : "open";
        WarehouseId = IsMine(WarehouseId) ? WarehouseId : null;

        try
        {
            Transfers = await D365.GetTransfersAsync(Token, WarehouseId, Direction, Status, 200, ct);
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }
    }
}
