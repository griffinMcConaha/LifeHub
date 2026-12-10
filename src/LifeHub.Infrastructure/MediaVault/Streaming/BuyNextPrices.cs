using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Streaming;

/// <summary>A Discogs price for an album not in the library yet.</summary>
public sealed record BuyNextPrice(string Album, string Artist, decimal? Lowest, string Currency, int ForSale, string? Format, int? DiscogsReleaseId);

/// <summary>
/// Looks up "what to buy next" albums on Discogs when asked (decision 044): the vinyl release
/// that matches, then its lowest listing. Cached for a day, so pressing the button again is free.
/// Needs the Discogs token, as all Discogs prices do.
/// </summary>
public sealed partial class BuyNextPrices(IDiscogsClient discogs, IMemoryCache cache, ILogger<BuyNextPrices> logger)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromDays(1);

    public bool Available => discogs.HasToken;

    public async Task<IReadOnlyList<BuyNextPrice>> CheckAsync(IEnumerable<BuyNextHint> hints, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hints);
        if (!Available) return [];
        var prices = new List<BuyNextPrice>();
        foreach (var hint in hints)
        {
            var key = "buynext:price:" + StreamingMatch.TitleKey(hint.Album) + "|" + hint.Artist.ToUpperInvariant();
            if (!cache.TryGetValue(key, out BuyNextPrice? price))
            {
                try
                {
                    price = await LookUpAsync(hint, cancellationToken);
                    cache.Set(key, price, CacheFor);
                }
                catch (HttpRequestException ex)
                {
                    LogFailed(logger, hint.Album, ex.Message);
                    continue;   // not cached: the next press tries again
                }
            }
            if (price is not null) prices.Add(price);
        }
        return prices;
    }

    private async Task<BuyNextPrice?> LookUpAsync(BuyNextHint hint, CancellationToken cancellationToken)
    {
        var candidates = await discogs.SearchAsync(new LookupQuery(LookupKind.Text, hint.Query), cancellationToken);
        var title = StreamingMatch.TitleKey(hint.Album);
        var matching = candidates.Where(c => c.Source == LookupSource.Discogs && StreamingMatch.TitleKey(c.Title) == title).ToList();
        var pick = matching.FirstOrDefault(c => c.Format == ReleaseFormat.Vinyl) ?? matching.FirstOrDefault();
        if (pick is null || !int.TryParse(pick.SourceId, out var id)) return new BuyNextPrice(hint.Album, hint.Artist, null, "USD", 0, null, null);
        var stats = await discogs.GetMarketStatsAsync(id, cancellationToken);
        return new BuyNextPrice(hint.Album, hint.Artist, stats?.LowestPrice, stats?.Currency ?? "USD", stats?.ForSale ?? 0, pick.FormatDisplay, id);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Price check for {Album} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string album, string error);
}
