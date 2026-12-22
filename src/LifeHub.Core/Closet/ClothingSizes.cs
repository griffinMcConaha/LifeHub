using System.Text.RegularExpressions;

namespace LifeHub.Core.Closet;

/// <summary>
/// Sizes as tags print them, written one way. Used on what the reader saw, so a care symbol, a style number or a
/// line of washing instructions never ends up as a size. What the owner types is kept as typed.
/// </summary>
public static partial class ClothingSizes
{
    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["EXTRA SMALL"] = "XS", ["X-SMALL"] = "XS", ["XSMALL"] = "XS",
        ["SMALL"] = "S", ["MEDIUM"] = "M", ["MED"] = "M", ["LARGE"] = "L",
        ["EXTRA LARGE"] = "XL", ["X-LARGE"] = "XL", ["XLARGE"] = "XL",
        ["XX-LARGE"] = "XXL", ["2X-LARGE"] = "XXL", ["2XL"] = "XXL", ["XXXL"] = "3XL",
        ["ONE SIZE"] = "One size", ["ONE SIZE FITS ALL"] = "One size", ["ONE SIZE FITS MOST"] = "One size",
        ["OS"] = "One size", ["O/S"] = "One size", ["OSFA"] = "One size", ["OSFM"] = "One size",
    };

    /// <summary>"Size: Medium" → "M", "W32 L30" → "32x30", "US 10.5" → "10.5"; null for anything that isn't a size.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        s = Prefix().Replace(s, "");
        if (Words.TryGetValue(s, out var word)) return word;
        if (Letters().IsMatch(s)) return s;
        if (WaistAndLength().Match(s) is { Success: true } jeans) return $"{jeans.Groups[1].Value}x{jeans.Groups[2].Value}";
        if (Number().IsMatch(s) || NeckAndSleeve().IsMatch(s) || Foreign().IsMatch(s)) return s;
        return null;
    }

    [GeneratedRegex(@"^(SIZE|SZ|TALLA|TAILLE)\s*[:.]?\s*|^US\s+(?=\d)")]
    private static partial Regex Prefix();

    // S, XXL, 3XL, LT (tall), S/M.
    [GeneratedRegex(@"^(XXS|XS|S|M|L|XL|XXL|[3-6]XL)(T|/(S|M|L|XL|XXL))?$")]
    private static partial Regex Letters();

    // 32x30, 32 X 30, 32/30, W32 L30.
    [GeneratedRegex(@"^W?\s?(\d{2})\s?[X×/ ]\s?L?\s?(\d{2})$")]
    private static partial Regex WaistAndLength();

    // A waist, a dress size or a shoe size, with an optional width: 34, 8, 10.5, 10.5 D, 9 EE.
    [GeneratedRegex(@"^\d{1,2}(\.5)?( ?(D|E|EE|W|M))?$")]
    private static partial Regex Number();

    // 15.5 32/33.
    [GeneratedRegex(@"^1\d(\.5)? \d{2}/\d{2}$")]
    private static partial Regex NeckAndSleeve();

    [GeneratedRegex(@"^(EU|UK) ?\d{1,2}(\.5)?$")]
    private static partial Regex Foreign();
}
