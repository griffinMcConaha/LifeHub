using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

/// <summary>"IsThereAnyDeal" section. The API key is a server-side secret (Docker secret IsThereAnyDeal__ApiKey).</summary>
public sealed class ItadOptions
{
    public const string SectionName = "IsThereAnyDeal";
    public string? ApiKey { get; set; }
    /// <summary>Two-letter country for prices.</summary>
    public string Country { get; set; } = "US";
}

/// <summary>
/// Steam games: IsThereAnyDeal's free API, which follows Steam and the other authorised PC stores
/// (no key resellers). Its terms ask apps to cache and not run at the rate limit; one lookup per game
/// is cached for a week and prices are asked for every 6 hours, far under the 1,000 per 5 minutes.
/// </summary>
public sealed class ItadSource(HttpClient http, IMemoryCache cache, IOptions<ItadOptions> options) : IPriceWatchSource
{
    public const string ClientName = "itad";
    public const string BaseUrl = "https://api.isthereanydeal.com/";

    public string Name => "IsThereAnyDeal";
    public IReadOnlyCollection<PriceWatchKind> Kinds { get; } = [PriceWatchKind.SteamGame];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ApiKey);
    public string NotSetUp => "Steam prices need an IsThereAnyDeal API key on the server";

    private string Key => Uri.EscapeDataString(options.Value.ApiKey!.Trim());

    public async Task<SourceResult> CheckAsync(Core.MediaVault.Entities.PriceWatch watch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (!IsConfigured) return SourceResult.Missing(NotSetUp);
        if (watch.SteamAppId is not { } appId) return SourceResult.Missing("Add the game's Steam store link");
        var game = await LookUpAsync(appId, cancellationToken);
        if (game is null) return SourceResult.Missing("IsThereAnyDeal doesn't know this Steam game");

        var country = Uri.EscapeDataString(options.Value.Country.Trim().ToUpperInvariant());
        using var response = await http.PostAsJsonAsync($"games/prices/v3?key={Key}&country={country}", new[] { game.Id }, cancellationToken);
        // The key is in the query string, so never echo the URL into an error.
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"IsThereAnyDeal answered {(int)response.StatusCode}.", null, response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var quote = CheapestDeal(doc.RootElement, game);
        return quote is null ? SourceResult.Missing("No store is selling it right now") : SourceResult.Found(quote);
    }

    internal sealed record ItadGame(string Id, string? Slug, string? Title);

    private async Task<ItadGame?> LookUpAsync(int appId, CancellationToken cancellationToken)
    {
        var cacheKey = "itad:app:" + appId.ToString(CultureInfo.InvariantCulture);
        if (cache.TryGetValue(cacheKey, out ItadGame? cached)) return cached;
        using var response = await http.GetAsync($"games/lookup/v1?key={Key}&appid={appId.ToString(CultureInfo.InvariantCulture)}", cancellationToken);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"IsThereAnyDeal answered {(int)response.StatusCode}.", null, response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var game = ParseLookup(doc.RootElement);
        cache.Set(cacheKey, game, TimeSpan.FromDays(7));
        return game;
    }

    internal static ItadGame? ParseLookup(JsonElement root)
    {
        if (!root.TryGetProperty("found", out var found) || found.ValueKind != JsonValueKind.True) return null;
        if (!root.TryGetProperty("game", out var g) || g.ValueKind != JsonValueKind.Object) return null;
        var id = Str(g, "id");
        return id is null ? null : new ItadGame(id, Str(g, "slug"), Str(g, "title"));
    }

    /// <summary>The cheapest current deal across the stores IsThereAnyDeal lists for the game.</summary>
    internal static PriceQuote? CheapestDeal(JsonElement root, ItadGame game)
    {
        if (root.ValueKind != JsonValueKind.Array) return null;
        PriceQuote? best = null;
        foreach (var entry in root.EnumerateArray())
        {
            if (Str(entry, "id") != game.Id || !entry.TryGetProperty("deals", out var deals) || deals.ValueKind != JsonValueKind.Array) continue;
            foreach (var deal in deals.EnumerateArray())
            {
                if (!deal.TryGetProperty("price", out var price) || !price.TryGetProperty("amount", out var amountEl) || !amountEl.TryGetDecimal(out var amount)) continue;
                var currency = Str(price, "currency") ?? "USD";
                var shop = deal.TryGetProperty("shop", out var s) ? Str(s, "name") : null;
                var cut = deal.TryGetProperty("cut", out var c) && c.TryGetInt32(out var pct) && pct > 0 ? $", {pct}% off" : "";
                // Deal links are IsThereAnyDeal's own redirects to the store; the game's page lists them all.
                var url = Str(deal, "url") is { } u && u.StartsWith("https://", StringComparison.Ordinal) ? u
                    : game.Slug is { } slug ? "https://isthereanydeal.com/game/" + Uri.EscapeDataString(slug) + "/info/" : null;
                if (best is null || amount < best.Price)
                    best = new PriceQuote(amount, currency, shop ?? "a PC store", url, (game.Title ?? "This game") + (shop is null ? "" : " at " + shop) + cut);
            }
        }
        return best;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
