using System.Globalization;

namespace LifeHub.Core.Common;

/// <summary>The small pieces LifeHub's sentences are built from, so a count or a list reads the same everywhere.</summary>
public static class Phrases
{
    /// <summary>"1 task", "3 tasks"; with <paramref name="grouped"/>, "1,240 plays".</summary>
    public static string Count(int n, string noun, bool grouped = false) =>
        $"{n.ToString(grouped ? "N0" : "D", CultureInfo.InvariantCulture)} {noun}{(n == 1 ? "" : "s")}";

    /// <summary>"once", "twice", "3 times".</summary>
    public static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";

    /// <summary>"a", "a and b", "a, b and c"; nothing for an empty list.</summary>
    public static string Join(IReadOnlyList<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return parts.Count switch
        {
            0 => "",
            1 => parts[0],
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
        };
    }

    /// <summary>"1st", "2nd", "11th", "23rd".</summary>
    public static string Ordinal(int n) =>
        n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>The first letter in upper case, the rest as it was.</summary>
    public static string Capitalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
