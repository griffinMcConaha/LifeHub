using System.Net;
using System.Text;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>Response shape of UPCitemdb's trial lookup and search; the games are fictional.</summary>
public sealed class UpcItemDbClientTests
{
    private const string Lookup = """
        { "code": "OK", "total": 3, "offset": 0, "items": [
            { "ean": "0711719000011", "upc": "711719000011", "title": "Starfall Tactics - PlayStation 5",
              "brand": "Moonlight Games", "category": "Media > Video Games > Video Game Software",
              "images": [ "http://example.com/plain.jpg", "https://i5.walmartimages.com/asr/starfall.jpg" ] },
            { "ean": "0711719000028", "upc": "711719000028", "title": "DualSense Wireless Controller for PlayStation 5 - Cosmic Red",
              "brand": "Sony", "category": "Electronics > Video Game Console Accessories" },
            { "ean": "0711719000011", "upc": "711719000011", "title": "Starfall Tactics (PS5)", "brand": "Moonlight Games",
              "category": "Media > Video Games" } ] }
        """;

    private const string Search = """
        { "code": "OK", "total": 2, "items": [
            { "upc": "045496000033", "title": "Lantern Keep: Echoes [Nintendo Switch]", "brand": "Harbor Play", "category": "Video Games" },
            { "upc": "045496000040", "title": "Nintendo Switch Console with Neon Joy-Con", "brand": "Nintendo", "category": "Video Game Consoles" } ] }
        """;

    private readonly StubHttp _http = new StubHttp()
        .Respond(u => u.AbsolutePath.EndsWith("/lookup", StringComparison.Ordinal), () => Json(Lookup))
        .Respond(u => u.AbsolutePath.EndsWith("/search", StringComparison.Ordinal), () => Json(Search));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private UpcItemDbClient Client() => new(_http.Client(UpcItemDbClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public async Task A_game_barcode_finds_the_game_not_the_controller()
    {
        var found = await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, "711719000011"), default);

        var c = Assert.Single(found);
        Assert.Equal("Starfall Tactics", c.Title);
        Assert.Equal(MediaType.Game, c.MediaType);
        Assert.Equal("PS5", c.Platform);
        Assert.Equal(ReleaseFormat.Disc, c.Format);
        Assert.Equal("Moonlight Games", c.ArtistDisplay);
        Assert.Equal("711719000011", c.Barcode);
        Assert.Equal("game:starfall tactics|ps5", c.GroupId);
        // Only an https image is kept.
        Assert.Equal(new Uri("https://i5.walmartimages.com/asr/starfall.jpg"), c.ThumbnailUrl);
    }

    [Fact]
    public async Task Details_come_from_the_search_without_another_request()
    {
        var client = Client();
        await client.SearchAsync(new LookupQuery(LookupKind.Barcode, "711719000011"), default);
        var before = _http.Requests.Count;

        var d = await client.GetDetailsAsync("711719000011", default);

        Assert.NotNull(d);
        Assert.Equal(before, _http.Requests.Count);
        Assert.Equal("Moonlight Games", Assert.Single(d.Artists).Name);
        Assert.Contains(d.Identifiers, i => i.Type == IdentifierType.Barcode && i.Value == "711719000011");
    }

    [Fact]
    public async Task Text_names_a_platform_to_search_and_switch_games_are_cartridges()
    {
        var found = await Client().SearchAsync(new LookupQuery(LookupKind.Text, "lantern keep switch"), default);

        var c = Assert.Single(found);
        Assert.Equal("Lantern Keep: Echoes", c.Title);
        Assert.Equal("Switch", c.Platform);
        Assert.Equal(ReleaseFormat.Cartridge, c.Format);
    }

    [Fact]
    public async Task Plain_text_books_and_catalog_numbers_spend_no_lookups()
    {
        var client = Client();
        Assert.Empty(await client.SearchAsync(new LookupQuery(LookupKind.Text, "kind of blue"), default));
        Assert.Empty(await client.SearchAsync(new LookupQuery(LookupKind.Barcode, "9780306406157"), default));
        Assert.Empty(await client.SearchAsync(new LookupQuery(LookupKind.CatalogNumber, "CL 1355"), default));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Used_up_daily_lookups_say_so()
    {
        var http = new StubHttp().Respond(_ => true, () => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var client = new UpcItemDbClient(http.Client(UpcItemDbClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SearchAsync(new LookupQuery(LookupKind.Barcode, "711719000011"), default));
        Assert.Contains("daily", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Marvel's Spider-Man 2 - PlayStation 5", "Marvel's Spider-Man 2")]
    [InlineData("Mario Kart 8 Deluxe - Nintendo Switch", "Mario Kart 8 Deluxe")]
    [InlineData("Halo Infinite (Xbox Series X)", "Halo Infinite")]
    [InlineData("NBA 2K27, PS5", "NBA 2K27")]
    [InlineData("Tetris", "Tetris")]
    public void Titles_lose_their_platform(string raw, string expected) => Assert.Equal(expected, UpcItemDbClient.CleanTitle(raw));

    [Theory]
    [InlineData("Zelda Tears of the Kingdom Nintendo Switch 2 Edition", "Switch 2")]
    [InlineData("Elden Ring PS4", "PS4")]
    [InlineData("Forza Horizon 5 Xbox One", "Xbox One")]
    [InlineData("Kind of Blue LP", null)]
    public void Platforms_are_read_from_the_title(string text, string? expected) => Assert.Equal(expected, UpcItemDbClient.PlatformOf(text)?.Name);
}
