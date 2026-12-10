using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>Against real MusicBrainz responses recorded for "In Rainbows" (XL Recordings, XLLP324).</summary>
public sealed class MusicBrainzClientTests
{
    private const string Mbid = "a58f4eb2-9829-37d5-b46c-e8163038e0f5";
    private readonly StubHttp _http = new StubHttp()
        .Json("query=barcode", "mb-search-barcode.json")
        .Json("query=catno", "mb-search-catno.json")
        .Json("release?query=", "mb-search-text.json")
        .Json($"release/{Mbid}", "mb-release.json");

    private MusicBrainzClient Client() => new(_http.Client(MusicBrainzClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public async Task A_barcode_search_maps_the_pressing()
    {
        var results = await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, "634904032418"), default);

        var r = Assert.Single(results);
        Assert.Equal(Mbid, r.SourceId);
        Assert.Equal("In Rainbows", r.Title);
        Assert.Equal("Radiohead", r.ArtistDisplay);
        Assert.Equal("XL Recordings", r.LabelName);
        Assert.Equal("XLLP324", r.CatalogNumber);
        Assert.Equal(ReleaseFormat.Vinyl, r.Format);
        Assert.Equal("12\" Vinyl", r.FormatDisplay);
        Assert.Equal("GB", r.Country);
        Assert.Equal(2007, r.Year);
        Assert.Equal("634904032418", r.Barcode);
        Assert.Equal("mb-group:6e335887-60ba-38f0-95af-fae7774336bf", r.GroupId);
        Assert.Null(r.ThumbnailUrl); // candidate lists never load remote images
        Assert.Contains("barcode%3A634904032418", _http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task A_text_search_returns_every_edition_in_one_album_group()
    {
        var results = await Client().SearchAsync(new LookupQuery(LookupKind.Text, "In Rainbows radiohead"), default);

        Assert.Equal(10, results.Count);
        Assert.All(results, r => Assert.Equal("mb-group:6e335887-60ba-38f0-95af-fae7774336bf", r.GroupId));
        Assert.Contains(results, r => r.Format == ReleaseFormat.Cassette);
        Assert.Contains(results, r => r.FormatDisplay == "2 × Digital Media");
        Assert.Contains(results, r => r.CatalogNumber is null && r.LabelName == "TBD Records"); // "[none]" catalog number
    }

    [Fact]
    public async Task Details_bring_tracks_genres_cover_and_the_discogs_link()
    {
        var d = await Client().GetDetailsAsync(Mbid, default);

        Assert.NotNull(d);
        var side = Assert.Single(d.Media);
        Assert.Equal(10, side.Tracks.Count);
        Assert.Equal(new TrackInfo("A1", "15 Step", 238), side.Tracks[0]);
        Assert.Equal(1174296, d.DiscogsReleaseId);
        Assert.Equal(Guid.Parse(Mbid), d.MusicBrainzReleaseId);
        Assert.Equal(new Uri($"https://coverartarchive.org/release/{Mbid}/front-1200"), d.CoverLargeUrl);
        Assert.Equal(new Uri($"https://coverartarchive.org/release/{Mbid}/front-500"), d.CoverThumbnailUrl);
        // The release has no genres of its own, so the album's top three are used.
        Assert.Equal(["Alternative Rock", "Rock", "Art Rock"], d.Genres);
        Assert.Equal(new ArtistCredit("Radiohead", "Radiohead", Guid.Parse("a74b1b7f-71a5-4011-9441-d0b5e4122711"), null), Assert.Single(d.Artists));
        Assert.Contains(d.Identifiers, i => i.Type == IdentifierType.Barcode && i.Value == "634904032418");
    }

    [Fact]
    public async Task Details_are_cached_so_a_second_look_costs_no_request()
    {
        var client = Client();
        await client.GetDetailsAsync(Mbid, default);
        await client.GetDetailsAsync(Mbid, default);

        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task Not_an_mbid_means_no_request()
    {
        Assert.Null(await Client().GetDetailsAsync("12345", default));
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData("AC/DC: Back in Black", @"AC\/DC\: Back in Black")]
    [InlineData("  (What's the Story)  ", @"\(What's the Story\)")]
    public void Lucene_characters_are_escaped(string input, string expected) =>
        Assert.Equal(expected, MusicBrainzClient.Escape(input));
}
