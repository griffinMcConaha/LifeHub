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

    public static string Range(decimal low, decimal high, string? currency) =>
        low == high ? Format(low, currency) : $"{Format(low, currency)}–{Format(high, currency)}";
}
