using System.Globalization;

namespace LifeHub.Web.MediaVault;

public static class Money
{
    public static string Format(decimal? amount, string? currency)
    {
        if (amount is null) return "—";
        var symbol = currency switch
        {
            "USD" or null => "$",
            "GBP" => "£",
            "EUR" => "€",
            "JPY" => "¥",
            "CAD" => "CA$",
            "AUD" => "A$",
            _ => currency + " ",
        };
        var digits = amount.Value >= 100 || amount.Value == Math.Round(amount.Value) ? "N0" : "N2";
        return symbol + amount.Value.ToString(digits, CultureInfo.InvariantCulture);
    }

    /// <summary>An estimate range in whole units ("$24–$34"): cents would suggest a precision it doesn't have.</summary>
    public static string Range(decimal low, decimal high, string? currency)
    {
        var lo = Math.Floor(low);
        var hi = Math.Ceiling(high);
        return lo == hi ? Format(lo, currency) : $"{Format(lo, currency)}–{Format(hi, currency)}";
    }
}
