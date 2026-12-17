using StorePortal.D365;

namespace StorePortal.Pages;

public sealed class IndexModel(StorePortalClient d365) : PortalPageModel(d365)
{
    public sealed record WarehouseCard(WarehouseInfo Warehouse, int ToReceive, int ToShip, int InTransitOut, int WithIssues);

    public List<WarehouseCard> Cards { get; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        List<TransferSummary> open = new();

        try
        {
            open = await D365.GetTransfersAsync(Token, null, "all", "open", 500, ct);
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }

        foreach (var w in MyWarehouses)
        {
            bool To(TransferSummary t) => string.Equals(t.ToWarehouseId, w.WarehouseId, StringComparison.OrdinalIgnoreCase);
            bool From(TransferSummary t) => string.Equals(t.FromWarehouseId, w.WarehouseId, StringComparison.OrdinalIgnoreCase);

            Cards.Add(new WarehouseCard(
                w,
                ToReceive: open.Count(t => To(t) && t.QtyInTransit > 0),
                ToShip: open.Count(t => From(t) && t.QtyRemainShip > 0),
                InTransitOut: open.Count(t => From(t) && t.QtyInTransit > 0),
                WithIssues: open.Count(t => (To(t) || From(t)) && t.HasOpenIssues)));
        }
    }
}
