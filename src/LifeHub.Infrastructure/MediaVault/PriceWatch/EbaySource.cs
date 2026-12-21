using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

/// <summary>"Ebay" section: a production keyset from developer.ebay.com. The cert id is a Docker secret (Ebay__ClientSecret).</summary>
public sealed class EbayOptions
{
    public const string SectionName = "Ebay";
    /// <summary>The keyset's App ID (client id).</summary>
    public string? ClientId { get; set; }
    /// <summary>The keyset's Cert ID (client secret).</summary>
    public string? ClientSecret { get; set; }
    /// <summary>Which eBay site to search.</summary>
    public string Marketplace { get; set; } = "EBAY_US";
}

/// <summary>
/// LEGO sets and boxed console games: the cheapest new Buy It Now listing on eBay, shipping included,
/// through the Browse API (the official, documented way; store pages aren't scraped). eBay's API
/// license asks that listing prices shown be no more than 6 hours old, which the 6-hourly check
/// keeps, and that eBay listings be shown apart from other sites' offers: each watch shows one
/// source. It only reads listings; nothing is bid on or bought.
/// </summary>
public sealed class EbaySource(HttpClient http, IOptions<EbayOptions> options, TimeProvider clock) : IPriceWatchSource
{
    public const string ClientName = "ebay";
    public const string BaseUrl = "https://api.ebay.com/";
    /// <summary>eBay's category ids: LEGO Complete Sets &amp; Packs, and Video Games.</summary>
    public const string LegoSets = "19006";
    public const string VideoGames = "139973";

    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private (string Token, DateTimeOffset Until)? _token;

    public string Name => "eBay";
    public IReadOnlyCollection<PriceWatchKind> Kinds { get; } = [PriceWatchKind.Lego, PriceWatchKind.ConsoleGame];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ClientId) && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);
    public string NotSetUp => "LEGO and console game prices need an eBay keyset on the server";

    public async Task<SourceResult> CheckAsync(Core.MediaVault.Entities.PriceWatch watch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (!IsConfigured) return SourceResult.Missing(NotSetUp);
        if (PriceWatchRules.EbayQuery(watch) is not { } query) return SourceResult.Missing("Add the words to search for");

        var category = watch.Kind == PriceWatchKind.Lego ? LegoSets : VideoGames;
        var currency = Uri.EscapeDataString(watch.Currency.ToUpperInvariant());
        // New condition, Buy It Now only (auctions end at prices nobody knows yet), cheapest first with shipping.
        var url = "buy/browse/v1/item_summary/search?q=" + Uri.EscapeDataString(query)
            + "&category_ids=" + category
            + "&filter=" + Uri.EscapeDataString($"conditionIds:{{1000}},buyingOptions:{{FIXED_PRICE}},priceCurrency:{currency}")
            + "&sort=price&limit=50";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(cancellationToken));
        request.Headers.Add("X-EBAY-C-MARKETPLACE-ID", options.Value.Marketplace);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) _token = null;
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"eBay answered {(int)response.StatusCode}.", null, response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var quote = Cheapest(doc.RootElement, query, watch.TargetPrice, watch.Currency);
        return quote is null ? SourceResult.Missing("No new Buy It Now listing matches right now") : SourceResult.Found(quote);
    }

    /// <summary>The cheapest listing whose title is the thing (not a manual or an empty box), shipping included.</summary>
    internal static PriceQuote? Cheapest(JsonElement root, string query, decimal target, string currency)
    {
        if (!root.TryGetProperty("itemSummaries", out var items) || items.ValueKind != JsonValueKind.Array) return null;
        PriceQuote? best = null;
        foreach (var item in items.EnumerateArray())
        {
            var title = Str(item, "title");
            if (title is null || !PriceWatchRules.ListingMatches(title, query)) continue;
            if (!item.TryGetProperty("price", out var priceEl) || Amount(priceEl) is not { } price) continue;
            if (!string.Equals(Str(priceEl, "currency"), currency, StringComparison.OrdinalIgnoreCase)) continue;
            var (shipping, known) = Shipping(item);
            var total = price + shipping;
            if (!PriceWatchRules.Plausible(total, target)) continue;
            var link = Str(item, "itemWebUrl") is { } u && u.StartsWith("https://", StringComparison.Ordinal) ? u : null;
            if (best is null || total < best.Price)
                best = new PriceQuote(total, currency.ToUpperInvariant(), "eBay", link, title + (known ? "" : " (plus shipping)"));
        }
        return best;
    }

    private static (decimal Cost, bool Known) Shipping(JsonElement item)
    {
        if (!item.TryGetProperty("shippingOptions", out var options) || options.ValueKind != JsonValueKind.Array) return (0, false);
        decimal? cheapest = null;
        foreach (var option in options.EnumerateArray())
        {
            if (option.TryGetProperty("shippingCost", out var cost) && Amount(cost) is { } c && (cheapest is null || c < cheapest)) cheapest = c;
        }
        return cheapest is { } v ? (v, true) : (0, false);
    }

    private static decimal? Amount(JsonElement money) =>
        Str(money, "value") is { } v && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>An application token (client credentials), kept until a few minutes before it expires.</summary>
    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            if (_token is { } t && t.Until > now) return t.Token;
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(options.Value.ClientId!.Trim() + ":" + options.Value.ClientSecret!.Trim()));
            using var request = new HttpRequestMessage(HttpMethod.Post, "identity/v1/oauth2/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["scope"] = "https://api.ebay.com/oauth/api_scope",
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"eBay's sign-in answered {(int)response.StatusCode}.", null, response.StatusCode);
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var token = Str(doc.RootElement, "access_token") ?? throw new HttpRequestException("eBay's sign-in sent no token.");
            var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
            _token = (token, now + TimeSpan.FromSeconds(Math.Max(60, seconds - 300)));
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }
}
