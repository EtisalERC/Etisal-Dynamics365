using Microsoft.AspNetCore.Mvc;
using StorePortal.D365;
using StorePortal.Reports;

namespace StorePortal.Pages.Reports;

/// <summary>Any report of the catalog: filters, table with totals, and the same rows as an Excel file.</summary>
public sealed class ViewModel(StorePortalClient d365) : ReportPageModel(d365)
{
    public const int MaxRowsShown = 500;

    [BindProperty(SupportsGet = true)]
    public string? Report { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? From { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? To { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    public ReportDefinition Definition { get; private set; } = ReportCatalog.All[0];
    public List<ReportRow> Rows { get; private set; } = new();
    public List<string> FilterValues { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (ReportCatalog.Find(Report) is null)
        {
            return RedirectToPage("/Reports/Index");
        }
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnGetExcelAsync(CancellationToken ct)
    {
        if (ReportCatalog.Find(Report) is null)
        {
            return RedirectToPage("/Reports/Index");
        }
        await LoadAsync(ct);
        return Error is null
            ? File(Xlsx.Write(Definition.Title, Definition.Columns, Rows), Xlsx.ContentType, $"{Definition.Title} {DateTime.Today:yyyy-MM-dd}.xlsx")
            : Page();
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Definition = ReportCatalog.Find(Report)!;
        if (Definition.HasPeriod)
        {
            To ??= DateOnly.FromDateTime(DateTime.Today);
            From ??= new DateOnly(To.Value.Year, To.Value.Month, 1);
        }

        try
        {
            var rows = await RowsAsync(Definition.Key, Definition.HasPeriod ? From : null, Definition.HasPeriod ? To : null, ct);
            if (Definition.FilterKey is { } key)
            {
                FilterValues = rows.Select(r => r.Text(key)).Where(v => v != "").Distinct().Order().ToList();
                if (!string.IsNullOrEmpty(Filter))
                {
                    rows = rows.Where(r => r.Text(key) == Filter).ToList();
                }
            }
            Rows = Definition.Sort(rows).ToList();
        }
        catch (PortalApiException ex) when (!ex.Redirects)
        {
            Error = ex.Message;
        }
    }
}
