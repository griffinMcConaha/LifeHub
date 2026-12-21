using System.Globalization;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>A price seen at one source.</summary>
public sealed record PriceQuote(decimal Price, string Currency, string Source, string? Url, string? Detail);

/// <summary>The rules behind the price watch (decision 075), kept free of I/O so they can be tested.</summary>
public static partial class PriceWatchRules
{
    /// <summary>
    /// Alert when the price is at or under the target, unless an alert already went out for this
    /// price or a lower one. A further drop alerts again; a rise back above the target re-arms it.
    /// </summary>
    public static bool ShouldAlert(decimal target, decimal? price, decimal? alertedPrice) =>
        price is { } p && p <= target && (alertedPrice is not { } a || p < a);

    /// <summary>The alerted price to keep after a check: cleared once the price is gone or above the target.</summary>
    public static decimal? KeepAlerted(decimal target, decimal? price, decimal? alertedPrice) =>
        price is { } p && p <= target ? alertedPrice : null;

    /// <summary>The cheapest quote in the watch's currency. Other currencies can't be compared, so they're left out.</summary>
    public static PriceQuote? Cheapest(IEnumerable<PriceQuote?> quotes, string currency) =>
        quotes.Where(q => q is not null && string.Equals(q.Currency, currency, StringComparison.OrdinalIgnoreCase))
            .OrderBy(q => q!.Price)
            .FirstOrDefault();

    /// <summary>
    /// A Steam app id from what the owner pasted: the number itself, or a store or SteamDB address
    /// ("store.steampowered.com/app/1145360/Hades/").
    /// </summary>
    public static int? SteamAppId(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var text = input.Trim();
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var plain)) return plain > 0 ? plain : null;
        var m = AppPath().Match(text);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }

    /// <summary>The eBay search words for a watch: a LEGO set number becomes "LEGO 10333".</summary>
    public static string? EbayQuery(PriceWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        var words = watch.SearchWords?.Trim();
        if (string.IsNullOrEmpty(words)) return null;
        return watch.Kind == PriceWatchKind.Lego && !words.Contains("lego", StringComparison.OrdinalIgnoreCase) ? "LEGO " + words : words;
    }

    // Titles with these are parts of the thing, not the thing.
    private static readonly string[] NotTheThing =
    [
        "instructions", "instruction manual", "manual only", "box only", "empty box", "case only", "no game",
        "sticker", "minifig only", "minifigure only", "parts only", "bricks only", "custom", "replacement",
        "artwork", "poster", "digital code", "code only", "steelbook only", "read description", "for parts",
    ];

    /// <summary>
    /// Whether an eBay listing title is for the watched thing: every search word is in it, and it isn't
    /// an instruction booklet, an empty box or a loose minifigure.
    /// </summary>
    public static bool ListingMatches(string title, string query)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(query);
        var t = Normalise(title);
        if (NotTheThing.Any(w => t.Contains(w, StringComparison.Ordinal))) return false;
        var words = Normalise(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var titleWords = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return words.Length > 0 && words.All(titleWords.Contains);
    }

    /// <summary>
    /// A listing far below the target is almost always a part or a misdescribed lot, so prices under
    /// a fifth of the target aren't trusted. Records come from Discogs and aren't filtered.
    /// </summary>
    public static bool Plausible(decimal price, decimal target) => price > 0 && price >= target * 0.2m;

    /// <summary>One short line for the page and the alert: "$38.99 on eBay, $11.00 under your target".</summary>
    public static string Status(PriceWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (watch.Price is not { } price) return watch.CheckProblem ?? (watch.CheckedAt is null ? "Not checked yet" : "No price found at the last check");
        var gap = Math.Abs(watch.TargetPrice - price);
        var where = watch.PriceSource is { } s ? " on " + s : "";
        return price <= watch.TargetPrice
            ? gap == 0 ? $"{Format(price, watch.Currency)}{where}, right at your target" : $"{Format(price, watch.Currency)}{where}, {Format(gap, watch.Currency)} under your target"
            : $"{Format(price, watch.Currency)}{where}, {Format(gap, watch.Currency)} above your target";
    }

    public static string Format(decimal amount, string currency) =>
        string.Equals(currency, "USD", StringComparison.OrdinalIgnoreCase)
            ? amount.ToString("$#,0.00", CultureInfo.InvariantCulture)
            : amount.ToString("#,0.00", CultureInfo.InvariantCulture) + " " + currency.ToUpperInvariant();

    private static string Normalise(string text) =>
        Space().Replace(NotWord().Replace(text.ToLowerInvariant(), " "), " ").Trim();

    [GeneratedRegex(@"/app/(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex AppPath();

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex NotWord();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Space();
}
