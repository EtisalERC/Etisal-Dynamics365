using StorePortal.D365;
using StorePortal.Reports;

namespace StorePortal.Pages.Reports;

public sealed class IndexModel(StorePortalClient d365) : ReportPageModel(d365)
{
    /// <summary>A transfer is late when it is still on the way this many days after shipping.</summary>
    public const int LateTransferDays = 3;

    public sealed record MethodTotal(string Method, decimal Amount);
    public sealed record ItemSales(string Name, decimal Units, decimal Available);
    public sealed record DaySales(DateOnly Date, decimal Amount);

    public Dictionary<string, decimal> Totals { get; } = new();
    public DateOnly Today { get; private set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly MonthStart => new(Today.Year, Today.Month, 1);
    public List<MethodTotal> Collected { get; private set; } = new();
    public List<MethodTotal> Owed { get; private set; } = new();
    public List<DaySales> Days { get; private set; } = new();
    public List<ItemSales> Best { get; private set; } = new();
    public int TransfersOnTheWay { get; private set; }
    public int TransfersLate { get; private set; }
    public bool Loaded { get; private set; }

    public decimal this[string key] => Totals.GetValueOrDefault(key);

    public async Task OnGetAsync(CancellationToken ct)
    {
        try
        {
            var summary = await D365.GetManagerReportAsync<ReportRow>(Token, "summary", WarehouseId, null, null, ct);
            foreach (var key in summary.Values.Keys)
            {
                Totals[key] = summary.Number(key);
            }
            if (DateOnly.TryParse(summary.Text("today"), out var today))
            {
                Today = today;
            }

            var chartStart = Today.AddDays(-13);
            var payments = RowsAsync("payments", MonthStart, Today, ct);
            var owed = RowsAsync("owed", null, null, ct);
            var sales = RowsAsync("sales", chartStart, Today, ct);
            var best = RowsAsync("bestSellers", MonthStart, Today, ct);
            var transfers = D365.GetTransfersAsync(Token, WarehouseId, "incoming", "open", 500, ct);
            await Task.WhenAll(payments, owed, sales, best, transfers);

            Collected = ByMethod(await payments, "amount");
            Owed = ByMethod(await owed, "owed");

            var byDay = (await sales).GroupBy(r => r.Text("date")).ToDictionary(g => g.Key, g => g.Sum(r => r.Number("amount")));
            Days = Enumerable.Range(0, 14).Select(i => chartStart.AddDays(i))
                .Select(d => new DaySales(d, byDay.GetValueOrDefault(d.ToString("yyyy-MM-dd")))).ToList();

            Best = (await best).GroupBy(r => r.Text("itemId"))
                .Select(g => new ItemSales(g.First().Text("itemName"), g.Sum(r => r.Number("units")), g.Sum(r => r.Number("available"))))
                .OrderByDescending(i => i.Units).Take(5).ToList();

            var onTheWay = (await transfers).Where(t => t.QtyInTransit > 0).ToList();
            TransfersOnTheWay = onTheWay.Count;
            TransfersLate = onTheWay.Count(t => DateOnly.TryParse(t.ShipDate, out var shipped) && shipped.AddDays(LateTransferDays) < Today);
            Loaded = true;
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }
    }

    private static List<MethodTotal> ByMethod(IEnumerable<ReportRow> rows, string amount) =>
        rows.GroupBy(r => r.Text("method")).Select(g => new MethodTotal(g.Key, g.Sum(r => r.Number(amount))))
            .OrderByDescending(m => m.Amount).ToList();

    /// <summary>The change against the previous period, or null when there is nothing to compare with.</summary>
    public static string? Change(decimal now, decimal before)
    {
        if (before <= 0)
        {
            return null;
        }
        var percent = Math.Round((now - before) / before * 100);
        return percent == 0 ? "same as" : $"{Math.Abs(percent):N0}% {(percent > 0 ? "more" : "less")} than";
    }
}
