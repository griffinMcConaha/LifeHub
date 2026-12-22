using System.Net;
using System.Text;
using System.Text.Json;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.MediaVault.PriceWatch;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class PriceWatchSourceTests
{
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 12, 0, 0));

    [Fact]
    public void Ebay_picks_the_cheapest_real_listing_with_shipping()
    {
        using var doc = JsonDocument.Parse(StubHttp.Fixture("ebay-search-lego.json"));

        var quote = EbaySource.Cheapest(doc.RootElement, "LEGO 10333", 400, "USD");

        // The $12 booklet and the other set are skipped; unknown shipping is said, not guessed.
        Assert.NotNull(quote);
        Assert.Equal(380.00m, quote.Price);
        Assert.Equal("https://www.ebay.com/itm/1004", quote.Url);
        Assert.EndsWith("(plus shipping)", quote.Detail);
    }

    [Fact]
    public void Ebay_adds_the_shipping_to_the_price()
    {
        using var doc = JsonDocument.Parse(StubHttp.Fixture("ebay-search-lego.json"));

        var quote = EbaySource.Cheapest(doc.RootElement, "LEGO 10333 sealed new", 400, "USD");

        Assert.Equal(414.99m, quote!.Price);
    }

    [Fact]
    public async Task Ebay_signs_in_once_and_searches_new_buy_it_now_listings_in_the_lego_category()
    {
        var http = new StubHttp()
            .Respond(u => u.AbsolutePath.EndsWith("/oauth2/token", StringComparison.Ordinal),
                () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"tok-1","expires_in":7200,"token_type":"Application Access Token"}""", Encoding.UTF8, "application/json") })
            .Json("/item_summary/search", "ebay-search-lego.json");
        var source = new EbaySource(http.Client(EbaySource.BaseUrl), Options.Create(new EbayOptions { ClientId = "app", ClientSecret = "cert" }), _clock);
        var watch = new PriceWatch { Name = "Barad-dûr", Kind = PriceWatchKind.Lego, SearchWords = "10333", TargetPrice = 400 };

        var first = await source.CheckAsync(watch, default);
        await source.CheckAsync(watch, default);

        Assert.Equal(380.00m, first.Quote!.Price);
        Assert.Single(http.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/oauth2/token", StringComparison.Ordinal));
        var search = http.Requests.Last();
        var query = Uri.UnescapeDataString(search.RequestUri!.Query);
        Assert.Contains("q=LEGO 10333", query, StringComparison.Ordinal);
        Assert.Contains("category_ids=" + EbaySource.LegoSets, query, StringComparison.Ordinal);
        Assert.Contains("conditionIds:{1000}", query, StringComparison.Ordinal);
        Assert.Contains("buyingOptions:{FIXED_PRICE}", query, StringComparison.Ordinal);
        Assert.Equal("Bearer", search.Headers.Authorization!.Scheme);
        Assert.Equal("tok-1", search.Headers.Authorization.Parameter);
        Assert.Equal("EBAY_US", search.Headers.GetValues("X-EBAY-C-MARKETPLACE-ID").Single());
    }

    [Fact]
    public async Task Ebay_without_a_keyset_asks_nothing()
    {
        var http = new StubHttp();
        var source = new EbaySource(http.Client(EbaySource.BaseUrl), Options.Create(new EbayOptions()), _clock);

        var result = await source.CheckAsync(new PriceWatch { Name = "x", Kind = PriceWatchKind.Lego, SearchWords = "10333", TargetPrice = 1 }, default);

        Assert.False(source.IsConfigured);
        Assert.Null(result.Quote);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Steam_prices_come_from_the_cheapest_isthereanydeal_store()
    {
        var http = new StubHttp().Json("/games/lookup/v1", "itad-lookup.json").Json("/games/prices/v3", "itad-prices.json");
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var source = new ItadSource(http.Client(ItadSource.BaseUrl), cache, Options.Create(new ItadOptions { ApiKey = "k" }));
        var watch = new PriceWatch { Name = "Hades", Kind = PriceWatchKind.SteamGame, SteamAppId = 1145360, TargetPrice = 15 };

        var result = await source.CheckAsync(watch, default);
        await source.CheckAsync(watch, default);

        Assert.Equal(12.49m, result.Quote!.Price);
        Assert.Equal("Steam", result.Quote.Source);
        Assert.Equal("https://itad.link/018d937f/steam/", result.Quote.Url);
        Assert.Contains("50% off", result.Quote.Detail, StringComparison.Ordinal);
        // The game lookup is cached; only the prices are asked again.
        Assert.Single(http.Requests, r => r.RequestUri!.AbsolutePath.Contains("/lookup/", StringComparison.Ordinal));
        Assert.Contains("appid=1145360", http.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_steam_game_says_so()
    {
        var http = new StubHttp().Respond(u => u.AbsolutePath.Contains("/lookup/", StringComparison.Ordinal),
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"found":false}""", Encoding.UTF8, "application/json") });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var source = new ItadSource(http.Client(ItadSource.BaseUrl), cache, Options.Create(new ItadOptions { ApiKey = "k" }));

        var result = await source.CheckAsync(new PriceWatch { Name = "x", Kind = PriceWatchKind.SteamGame, SteamAppId = 1, TargetPrice = 5 }, default);

        Assert.Null(result.Quote);
        Assert.Contains("doesn't know", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_api_key_never_shows_in_an_error()
    {
        var http = new StubHttp().Respond(_ => true, () => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var source = new ItadSource(http.Client(ItadSource.BaseUrl), cache, Options.Create(new ItadOptions { ApiKey = "secret-key" }));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => source.CheckAsync(new PriceWatch { Name = "x", Kind = PriceWatchKind.SteamGame, SteamAppId = 1, TargetPrice = 5 }, default));

        Assert.DoesNotContain("secret-key", ex.Message, StringComparison.Ordinal);
    }
}
