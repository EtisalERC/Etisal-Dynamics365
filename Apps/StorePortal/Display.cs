using System.Globalization;

namespace StorePortal;

/// <summary>Formatting helpers for the pages.</summary>
public static class Display
{
    /// <summary>Whole quantities without decimals; others with up to two.</summary>
    public static string Qty(decimal qty) =>
        qty == decimal.Truncate(qty) ? qty.ToString("N0", CultureInfo.CurrentCulture) : qty.ToString("N2", CultureInfo.CurrentCulture);

    public static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>A UTC time from D365 shown in the server's local time.</summary>
    public static string DateTime(string? utc) =>
        DateTimeOffset.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value) && value.Year > 1900
            ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : "";

    public static string Date(string? date) =>
        System.DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) && value.Year > 1900
            ? value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "";
}
