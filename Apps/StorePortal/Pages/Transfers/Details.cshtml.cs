using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Transfers;

public sealed class DetailsModel(StorePortalClient d365) : PortalPageModel(d365)
{
    [BindProperty(SupportsGet = true)]
    public string Id { get; set; } = "";

    public TransferDetail? Transfer { get; private set; }

    /// <summary>Scanned serial numbers to ship, per line number (one text box per serial line).</summary>
    [BindProperty]
    public Dictionary<int, string> ShipSerials { get; set; } = new();

    /// <summary>Ticked serial numbers to receive, as "lineNum|serial".</summary>
    [BindProperty]
    public List<string> ReceivedSerials { get; set; } = new();

    /// <summary>Quantity received per line, for items without serial numbers.</summary>
    [BindProperty]
    public Dictionary<int, decimal> ReceivedQty { get; set; } = new();

    [BindProperty]
    public string? Note { get; set; }

    public bool CanShipHere => Transfer is { CanShip: true } && IsMine(Transfer.FromWarehouseId);

    public bool CanReceiveHere => Transfer is { CanReceive: true } && IsMine(Transfer.ToWarehouseId);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        return Transfer is null && Error is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostShipAsync(CancellationToken ct)
    {
        var serials = ShipSerials.ToDictionary(kv => kv.Key, kv => SplitSerials(kv.Value));

        try
        {
            var result = await D365.ShipTransferAsync(Token, Id, serials, ct);
            Notice = $"Transfer {result.TransferId} is shipped.";
            return RedirectToPage(new { id = Id });
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
            await LoadAsync(ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostReceiveAllAsync(CancellationToken ct)
    {
        try
        {
            var result = await D365.ReceiveTransferAsync(Token, Id, partial: false, [], Note, ct);
            Notice = $"Received {Display.Qty(result.Received)} on transfer {result.TransferId}.";
            return RedirectToPage(new { id = Id });
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
            await LoadAsync(ct);
            return Page();
        }
    }

    /// <summary>Receives what was ticked or counted; D365 records everything else in transit as missing.</summary>
    public async Task<IActionResult> OnPostReceiveAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (Transfer is null)
        {
            return Page();
        }

        var ticked = ReceivedSerials
            .Select(v => v.Split('|', 2))
            .Where(p => p.Length == 2 && int.TryParse(p[0], out _))
            .GroupBy(p => int.Parse(p[0]), p => p[1])
            .ToDictionary(g => g.Key, g => g.ToList());

        var lines = new List<ReceiveLine>();
        foreach (var line in Transfer.Lines.Where(l => l.QtyInTransit > 0))
        {
            if (line.SerialTracked)
            {
                lines.Add(new ReceiveLine { LineNum = line.Line, Serials = ticked.GetValueOrDefault(line.Line) ?? new() });
            }
            else
            {
                var qty = ReceivedQty.TryGetValue(line.Line, out var q) ? q : line.QtyInTransit;
                if (qty < 0 || qty > line.QtyInTransit)
                {
                    Error = $"Line {line.Line}: the quantity received must be between 0 and {Display.Qty(line.QtyInTransit)}.";
                    return Page();
                }
                lines.Add(new ReceiveLine { LineNum = line.Line, Qty = qty });
            }
        }

        try
        {
            var result = await D365.ReceiveTransferAsync(Token, Id, partial: true, lines, Note, ct);
            Notice = result.Missing > 0
                ? $"Received {Display.Qty(result.Received)}. {Display.Qty(result.Missing)} reported missing; the stock stays in transit until it is found or the D365 team resolves it."
                : $"Received {Display.Qty(result.Received)} on transfer {result.TransferId}.";
            return RedirectToPage(new { id = Id });
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
            await LoadAsync(ct);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        try
        {
            Transfer = await D365.GetTransferAsync(Token, Id, ct);
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error ??= ex.Message;
            Transfer = null;
        }
    }
}
