using System.Net;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.External;

public sealed class DiscogsClientTests
{
    private readonly StubHttp _http = new StubHttp()
        // Most specific first: the collection POST path also contains "releases/9100001".
        .Respond(u => u.AbsolutePath.Contains("collection/folders/1/releases", StringComparison.Ordinal), () => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("""{"instance_id": 55500077, "resource_url": "https://api.discogs.com/users/collector/collection/folders/1/release/9100001/instance/55500077"}""") })
        .Json("database/search", "discogs-search.json")
        .Json("releases/9100001", "discogs-release.json")
        .Json("collection/folders/0/releases", "discogs-collection.json")
        .Json("marketplace/stats/9100001", "discogs-stats.json")
        .Json("marketplace/stats/9100002", "discogs-stats-none.json")
        .Json("price_suggestions/9100001", "discogs-price-suggestions.json")
        .Respond(u => u.AbsolutePath.Contains("price_suggestions/9100002", StringComparison.Ordinal), () => new HttpResponseMessage(HttpStatusCode.Forbidden));

    private DiscogsClient Client(string? token = "fixture-token", string? user = "collector") =>
        new(_http.Client(DiscogsClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()), Options.Create(new DiscogsOptions { Token = token, Username = user }));

    [Fact]
    public async Task Without_a_token_it_is_unavailable_and_sends_nothing()
    {
        var client = Client(token: null);

        Assert.False(client.IsAvailable);
        Assert.Empty(await client.SearchAsync(new LookupQuery(LookupKind.Text, "salt"), default));
        Assert.Null(await client.GetDetailsAsync("9100001", default));
        Assert.Empty(await client.GetPriceSuggestionsAsync(9100001, default));
        Assert.Null(await client.AddToCollectionAsync(9100001, default));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Search_splits_artist_and_title_and_cleans_names()
    {
        var results = await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, "5012345678900"), default);

        Assert.Equal(2, results.Count);
        var lp = results[0];
        Assert.Equal("Salt & Static", lp.Title);
        Assert.Equal("Mira Okafor", lp.ArtistDisplay);
        Assert.Equal("Brightmoss Records", lp.LabelName);
        Assert.Equal("BMR 042", lp.CatalogNumber);
        Assert.Equal(ReleaseFormat.Vinyl, lp.Format);
        Assert.Equal("5012345678900", lp.Barcode);
        Assert.Equal(2019, lp.Year);
        Assert.Equal("discogs-master:600001", lp.GroupId);
        Assert.Null(lp.ThumbnailUrl);

        var cd = results[1];
        Assert.Equal(ReleaseFormat.CD, cd.Format);
        Assert.Null(cd.CatalogNumber); // "none"
        Assert.Null(cd.GroupId); // master_id 0
        Assert.Null(cd.Year);
        Assert.Contains("barcode=5012345678900", _http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task Details_map_runouts_sides_and_the_primary_image()
    {
        var d = await Client().GetDetailsAsync("9100001", default);

        Assert.NotNull(d);
        Assert.Equal("Mira Okafor & The Lantern Choir", d.Summary.ArtistDisplay);
        Assert.Equal("2 × Vinyl, LP, Album, Reissue, 180g", d.Summary.FormatDisplay);
        Assert.Equal(2, d.Summary.MediumCount);
        Assert.Equal("5012345678900", d.Summary.Barcode);
        Assert.Equal(2, d.Identifiers.Count(i => i.Type == IdentifierType.MatrixRunout));
        Assert.DoesNotContain(d.Identifiers, i => i.Type == IdentifierType.MasteringSid); // its value is "none"
        Assert.Equal(["Electronic", "Pop", "Synth-pop", "Downtempo"], d.Genres);
        Assert.Equal(new Uri("https://i.discogs.com/fixture-front.jpg"), d.CoverLargeUrl);
        Assert.Null(d.CoverThumbnailUrl); // the 600 px image doubles as the tile image; 150 px is too small

        // A/B on disc 1, C/D on disc 2; the heading is not a track.
        Assert.Equal(2, d.Media.Count);
        Assert.Equal(["A1", "A2", "B1"], d.Media[0].Tracks.Select(t => t.Position));
        Assert.Equal(["C1", "D1"], d.Media[1].Tracks.Select(t => t.Position));
        Assert.Equal(252, d.Media[0].Tracks[0].LengthSeconds);
        Assert.Null(d.Media[1].Tracks[1].LengthSeconds);
    }

    [Fact]
    public async Task Collection_items_carry_grades_notes_and_paging()
    {
        var page = await Client().GetCollectionAsync("collector", 1, default);

        Assert.Equal((1, 3, 212), (page.Page, page.Pages, page.Total));
        var first = page.Items[0];
        Assert.Equal(MediaCondition.VeryGoodPlus, first.MediaCondition);
        Assert.Equal(SleeveCondition.NearMint, first.SleeveCondition);
        Assert.Equal("Bought at a record fair", first.Notes);
        Assert.Equal(new DateTime(2024, 5, 18, 17, 21, 43, DateTimeKind.Utc), first.DateAdded);
        Assert.Equal("9100001", first.Release.SourceId);

        var second = page.Items[1];
        Assert.Null(second.MediaCondition);
        Assert.Equal(SleeveCondition.Generic, second.SleeveCondition);
        Assert.Equal("J. Vale", second.Release.ArtistDisplay);
        Assert.Null(second.Release.CatalogNumber);
    }

    [Fact]
    public async Task Prices_are_rounded_and_missing_seller_settings_mean_none()
    {
        var client = Client();

        var suggestions = await client.GetPriceSuggestionsAsync(9100001, default);
        Assert.Equal(8, suggestions.Count);
        Assert.Contains(new DiscogsPriceSuggestion(MediaCondition.NearMint, 41.26m, "USD"), suggestions);
        Assert.Empty(await client.GetPriceSuggestionsAsync(9100002, default));

        Assert.Equal(new DiscogsMarketStats(31.50m, "USD", 14), await client.GetMarketStatsAsync(9100001, default));
        Assert.Equal(new DiscogsMarketStats(null, null, 0), await client.GetMarketStatsAsync(9100002, default));
    }

    [Fact]
    public async Task Adding_to_the_collection_posts_to_the_uncategorized_folder()
    {
        Assert.Equal(55500077, await Client().AddToCollectionAsync(9100001, default));

        var request = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/users/collector/collection/folders/1/releases/9100001", request.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("Near Mint (NM or M-)", MediaCondition.NearMint)]
    [InlineData("Mint (M)", MediaCondition.Mint)]
    [InlineData("Good Plus (G+)", MediaCondition.GoodPlus)]
    [InlineData("Poor (P)", MediaCondition.Poor)]
    public void Grades_parse(string text, MediaCondition expected) =>
        Assert.Equal(expected, DiscogsClient.ParseMediaCondition(text));
}
