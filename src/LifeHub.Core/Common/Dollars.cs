using System.Globalization;

namespace LifeHub.Core.Common;

/// <summary>Dollar amounts as people read them, with a true minus sign in front of the $.</summary>
public static class Dollars
{
    /// <summary>"$1,234.50", "−$5.00".</summary>
    public static string Exact(decimal value) => Sign(value) + Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>"$1,235", "−$5".</summary>
    public static string Whole(decimal value) => Sign(value) + Math.Abs(Math.Round(value)).ToString("N0", CultureInfo.InvariantCulture);

    private static string Sign(decimal value) => value < 0 ? "−$" : "$";
}
