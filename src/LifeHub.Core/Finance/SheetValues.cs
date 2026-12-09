using System.Globalization;

namespace LifeHub.Core.Finance;

/// <summary>
/// Reads the formatted text Google Sheets returns ("$1,234.56", "($535)", "-$15.00", "12/20/2026",
/// "Nov 29, 2026", "Sep 2026", "TRUE", "76.4%"). Returns null for blanks and anything unparseable,
/// so a typo in one cell never hides a whole table.
/// </summary>
public static class SheetValues
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    private static readonly string[] DateFormats =
    [
        "M/d/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "MMM d, yyyy", "MMMM d, yyyy", "MMM d yyyy", "d MMM yyyy",
    ];

    private static readonly string[] MonthFormats = ["MMM yyyy", "MMMM yyyy", "yyyy-MM", "M/yyyy"];

    public static decimal? Money(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();
        var negative = false;
        if (s.StartsWith('(') && s.EndsWith(')')) { negative = true; s = s[1..^1]; }
        // "−" (U+2212) is what the sheet and the prototype use for minus in places.
        s = s.Replace('−', '-');
        if (s.StartsWith('-')) { negative = !negative; s = s[1..]; }
        if (s.StartsWith('+')) s = s[1..];
        s = s.Replace("$", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal).Trim();
        if (s.StartsWith('-')) { negative = !negative; s = s[1..]; }
        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? (negative ? -value : value)
            : null;
    }

    public static DateOnly? Date(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();
        if (DateOnly.TryParseExact(s, DateFormats, Us, DateTimeStyles.AllowWhiteSpaces, out var d)) return d;
        // ISO timestamps ("2026-08-14T13:00:00.000Z") from the Command Center backup.
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto) && s.Contains('T', StringComparison.Ordinal))
            return DateOnly.FromDateTime(dto.UtcDateTime);
        return null;
    }

    /// <summary>"Sep 2026" → the first of that month.</summary>
    public static DateOnly? Month(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateTime.TryParseExact(text.Trim(), MonthFormats, Us, DateTimeStyles.AllowWhiteSpaces, out var d)
            ? new DateOnly(d.Year, d.Month, 1)
            : null;
    }

    public static bool Bool(string? text) =>
        text is not null && (text.Trim().Equals("TRUE", StringComparison.OrdinalIgnoreCase)
            || text.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)
            || text.Trim() == "✓");

    /// <summary>"76.4%" → 0.764.</summary>
    public static decimal? Percent(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim().TrimEnd('%');
        return decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) ? v / 100m : null;
    }

    /// <summary>Plain text, trimmed; null when blank.</summary>
    public static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
