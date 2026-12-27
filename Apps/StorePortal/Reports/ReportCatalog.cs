using System.Text.Json;
using System.Text.Json.Serialization;

namespace StorePortal.Reports;

public enum ColumnKind { Text, Quantity, Money, Date, YesNo, Flag }

/// <param name="Total">Show the sum of the column under the table.</param>
public sealed record ReportColumn(string Key, string Label, ColumnKind Kind = ColumnKind.Text, bool Total = false)
{
    public bool IsNumber => Kind is ColumnKind.Money or ColumnKind.Quantity;
}

/// <summary>One row of a manager report, as D365 sent it.</summary>
public sealed class ReportRow
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement> Values { get; set; } = new();

    public string Text(string key) => !Values.TryGetValue(key, out var v) ? "" : v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.True => "Yes",
        JsonValueKind.False => "No",
        JsonValueKind.Null => "",
        _ => v.ToString()
    };

    public decimal Number(string key) =>
        Values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : 0;
}

/// <summary>A report the manager can open: which D365 report it reads and how to show it.</summary>
public sealed record ReportDefinition(string Key, string Title, string Explanation, ReportColumn[] Columns)
{
    /// <summary>The report covers a period; otherwise it shows the situation now.</summary>
    public bool HasPeriod { get; init; }

    /// <summary>Column whose value can be filtered with a list, and the label of that list.</summary>
    public string? FilterKey { get; init; }
    public string FilterLabel { get; init; } = "";

    /// <summary>Column to sort by, highest first.</summary>
    public string? SortKey { get; init; }

    public IEnumerable<ReportRow> Sort(IEnumerable<ReportRow> rows) => SortKey is null ? rows
        : Columns.First(c => c.Key == SortKey).IsNumber ? rows.OrderByDescending(r => r.Number(SortKey))
        : rows.OrderByDescending(r => r.Text(SortKey), StringComparer.Ordinal);
}

public static class ReportCatalog
{
    private static readonly ReportColumn Warehouse = new("warehouseId", "Warehouse");
    private static readonly ReportColumn Order = new("salesId", "Order");
    private static readonly ReportColumn Magento = new("magentoOrder", "Magento order");
    private static readonly ReportColumn Customer = new("customer", "Customer");
    private static readonly ReportColumn Status = new("status", "Order status", ColumnKind.Flag);

    public static readonly ReportDefinition[] All =
    [
        new("openOrders", "Open sales orders", "Orders that are not invoiced yet. Late means the requested ship date has passed.",
        [
            Order, Magento, Customer, Warehouse, Status,
            new("orderType", "Type"), new("channel", "Channel"),
            new("created", "Created", ColumnKind.Date), new("daysOpen", "Days open", ColumnKind.Quantity), new("daysLate", "Days late", ColumnKind.Quantity),
            new("amount", "Amount", ColumnKind.Money, true), new("paid", "Paid", ColumnKind.Money, true), new("owed", "Still owed", ColumnKind.Money, true)
        ]) { FilterKey = "status", FilterLabel = "Order status", SortKey = "daysOpen" },

        new("payments", "Payments collected", "Every payment recorded for an order of your warehouses. Not posted means finance still has to post it.",
        [
            new("date", "Date", ColumnKind.Date), Order, Magento, Customer, Warehouse,
            new("method", "Payment method"), new("posted", "Posted", ColumnKind.YesNo), Status, new("amount", "Amount", ColumnKind.Money, true)
        ]) { HasPeriod = true, FilterKey = "method", FilterLabel = "Payment method", SortKey = "date" },

        new("owed", "Money still owed", "Open orders that are not fully paid, and invoices that are still open.",
        [
            Order, Magento, Customer, Warehouse, Status,
            new("method", "Payment method"), new("invoiceId", "Invoice"), new("since", "Since", ColumnKind.Date), new("days", "Days", ColumnKind.Quantity),
            new("total", "Total", ColumnKind.Money, true), new("owed", "Still owed", ColumnKind.Money, true)
        ]) { FilterKey = "method", FilterLabel = "Payment method", SortKey = "days" },

        new("cod", "Cash on delivery not collected", "Delivered orders whose cash the courier has not handed over yet.",
        [
            new("courier", "Courier"), Order, Magento, Customer, Warehouse, new("invoiceId", "Invoice"),
            new("invoiceDate", "Invoiced", ColumnKind.Date), new("deliveryDate", "Delivered", ColumnKind.Date),
            new("days", "Days waiting", ColumnKind.Quantity), new("amount", "Amount", ColumnKind.Money, true)
        ]) { FilterKey = "courier", FilterLabel = "Courier", SortKey = "days" },

        new("sales", "Sales by day", "Invoiced sales less credit notes.",
        [
            new("date", "Date", ColumnKind.Date), Warehouse, new("orders", "Orders", ColumnKind.Quantity, true), new("units", "Units", ColumnKind.Quantity, true),
            new("net", "Before VAT", ColumnKind.Money, true), new("vat", "VAT", ColumnKind.Money, true), new("amount", "Sales with VAT", ColumnKind.Money, true)
        ]) { HasPeriod = true, SortKey = "date" },

        new("bestSellers", "Best-selling items", "Items invoiced in the period, most units first, with what is left in stock.",
        [
            new("itemId", "Item"), new("itemName", "Name"), Warehouse, new("units", "Units sold", ColumnKind.Quantity, true),
            new("amount", "Sales with VAT", ColumnKind.Money, true), new("available", "Available now", ColumnKind.Quantity)
        ]) { HasPeriod = true, SortKey = "units" },

        new("stock", "Stock on hand", "Low: sold in the last 30 days and 2 or fewer available. Slow: in stock, but not sold or received in the last 60 days.",
        [
            new("itemId", "Item"), new("itemName", "Name"), Warehouse, new("flag", "Attention", ColumnKind.Flag),
            new("onHand", "On hand", ColumnKind.Quantity, true), new("available", "Available", ColumnKind.Quantity, true),
            new("sold", "Sold in 30 days", ColumnKind.Quantity, true), new("lastSale", "Last sale", ColumnKind.Date)
        ]) { FilterKey = "flag", FilterLabel = "Attention", SortKey = "sold" },

        new("returns", "Courier returns to confirm", "Orders the courier could not deliver. The storekeeper confirms in D365 when the goods are back.",
        [
            Order, Magento, Customer, Warehouse, new("courier", "Courier"), new("reason", "Reason"),
            new("reported", "Reported", ColumnKind.Date), new("days", "Days waiting", ColumnKind.Quantity)
        ]) { FilterKey = "courier", FilterLabel = "Courier", SortKey = "days" }
    ];

    public static ReportDefinition? Find(string? key) => All.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
}
