using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;

namespace StorePortal.Pages.Transfers;

public sealed class CreateModel(StorePortalClient d365) : PortalPageModel(d365)
{
    public sealed class LineInput
    {
        public string? ItemId { get; set; }
        public decimal? Qty { get; set; }
        public string? Serials { get; set; }
    }

    [BindProperty(SupportsGet = true)]
    public string? FromWarehouseId { get; set; }

    [BindProperty]
    public string? ToWarehouseId { get; set; }

    /// <summary>Ship right away (the usual case), or only create the order and ship it later.</summary>
    [BindProperty]
    public bool ShipNow { get; set; } = true;

    [BindProperty]
    public List<LineInput> Lines { get; set; } = new();

    /// <summary>Warehouses the transfer can go to.</summary>
    public List<WarehouseInfo> Destinations { get; private set; } = new();

    /// <summary>Items in stock in the from warehouse, for the item list.</summary>
    public List<StockRow> Stock { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        FromWarehouseId = PickWarehouse(FromWarehouseId);
        while (Lines.Count < 3)
        {
            Lines.Add(new LineInput());
        }
        await LoadListsAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!IsMine(FromWarehouseId))
        {
            ModelState.AddModelError("", "Choose one of your warehouses to send from.");
        }
        if (string.IsNullOrWhiteSpace(ToWarehouseId))
        {
            ModelState.AddModelError("", "Choose the warehouse to send to.");
        }
        else if (string.Equals(ToWarehouseId, FromWarehouseId, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("", "The two warehouses must be different.");
        }

        var lines = new List<NewTransferLine>();
        var number = 0;
        foreach (var input in Lines)
        {
            number++;
            if (string.IsNullOrWhiteSpace(input.ItemId) && input.Qty is null && string.IsNullOrWhiteSpace(input.Serials))
            {
                continue;
            }

            var serials = SplitSerials(input.Serials);
            var qty = input.Qty ?? serials.Count;

            if (string.IsNullOrWhiteSpace(input.ItemId))
            {
                ModelState.AddModelError("", $"Row {number}: enter the item number.");
            }
            else if (qty <= 0)
            {
                ModelState.AddModelError("", $"Row {number}: enter a quantity, or scan the serial numbers.");
            }
            else
            {
                lines.Add(new NewTransferLine { ItemId = input.ItemId.Trim(), Qty = qty, Serials = serials });
            }
        }

        if (lines.Count == 0)
        {
            ModelState.AddModelError("", "Add at least one item.");
        }

        if (!ModelState.IsValid)
        {
            await LoadListsAsync(ct);
            return Page();
        }

        try
        {
            var result = await D365.CreateTransferAsync(Token, FromWarehouseId!, ToWarehouseId!.Trim(), ShipNow, lines, ct);
            Notice = ShipNow ? $"Transfer {result.TransferId} is created and shipped." : $"Transfer {result.TransferId} is created. Ship it when the goods leave.";
            return RedirectToPage("/Transfers/Details", new { id = result.TransferId });
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            // Nothing was saved: D365 creates and ships in one transaction.
            Error = ex.Message;
            await LoadListsAsync(ct);
            return Page();
        }
    }

    private async Task LoadListsAsync(CancellationToken ct)
    {
        try
        {
            Destinations = (await D365.GetWarehousesAsync(Token, ct))
                .Where(w => !string.Equals(w.WarehouseId, FromWarehouseId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (!string.IsNullOrEmpty(FromWarehouseId))
            {
                Stock = await D365.GetStockAsync(Token, FromWarehouseId, null, inStockOnly: true, top: 2000, ct);
            }
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error ??= ex.Message;
        }
    }
}
