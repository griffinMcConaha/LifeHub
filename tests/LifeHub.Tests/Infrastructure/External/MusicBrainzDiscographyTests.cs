using System.Net;
using System.Text;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>Response shapes trimmed from the MusicBrainz web service v2 documentation; artists are fictional.</summary>
public sealed class MusicBrainzDiscographyTests
{
    private const string ArtistId = "5b11f4ce-a62d-471e-81fc-a69a8278c7da";

    private const string ArtistSearch = $$"""
        { "artists": [
            { "id": "11111111-1111-1111-1111-111111111111", "name": "Juniper Vale Trio", "score": 100 },
            { "id": "{{ArtistId}}", "name": "Juniper Vale", "score": 98 } ] }
        """;

    private const string ReleaseGroups = """
        { "release-groups": [
            { "id": "c3", "title": "Orchard Weather", "primary-type": "Album", "secondary-types": [], "first-release-date": "1975-04" },
            { "id": "c1", "title": "Kettle Pond", "primary-type": "Album", "secondary-types": [], "first-release-date": "1971-09-01" },
            { "id": "c2", "title": "Live at the Mill", "primary-type": "Album", "secondary-types": ["Live"], "first-release-date": "1973" },
            { "id": "c4", "title": "Best Of", "primary-type": "Album", "secondary-types": ["Compilation"], "first-release-date": "1990" },
            { "id": "c5", "title": "A Single", "primary-type": "Single", "first-release-date": "1972" } ] }
        """;

    private static StubHttp Stub(string artistSearch = ArtistSearch) => new StubHttp()
        .Respond(u => u.AbsolutePath.EndsWith("/artist", StringComparison.Ordinal), () => Json(artistSearch))
        .Respond(u => u.AbsolutePath.EndsWith("/release-group", StringComparison.Ordinal), () => Json(ReleaseGroups));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static MusicBrainzClient Client(StubHttp http) => new(http.Client(MusicBrainzClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public async Task Studio_albums_only_oldest_first()
    {
        var http = Stub();
        var albums = await Client(http).GetArtistAlbumsAsync("Juniper Vale", Guid.Parse(ArtistId), default);

        Assert.NotNull(albums);
        Assert.Equal(["Kettle Pond 1971", "Orchard Weather 1975"], albums.Select(a => $"{a.Title} {a.Year}"));
        Assert.Equal("mb-group:c1", albums[0].GroupId);
        var request = Assert.Single(http.Requests); // a stored id skips the name search
        Assert.Contains($"artist={ArtistId}", request.RequestUri!.Query);
        Assert.Contains("type=album", request.RequestUri.Query);
    }

    [Fact]
    public async Task Without_an_id_the_name_must_match_exactly()
    {
        var http = Stub();
        var albums = await Client(http).GetArtistAlbumsAsync("juniper vale", null, default);

        Assert.NotNull(albums);
        Assert.Equal(2, http.Requests.Count);
        Assert.Contains($"artist={ArtistId}", http.Requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task A_near_miss_is_not_found_and_nothing_more_is_asked()
    {
        var http = Stub("""{ "artists": [ { "id": "11111111-1111-1111-1111-111111111111", "name": "Juniper Vale", "score": 80 } ] }""");
        var albums = await Client(http).GetArtistAlbumsAsync("Juniper Vale", null, default);

        Assert.Null(albums);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Discovery_reports_a_failing_artist_and_carries_on()
    {
        var mb = new ScriptedMusicBrainz();
        var discovery = new Discovery(mb, NullLogger<Discovery>.Instance);
        var now = new DateTime(2026, 12, 9);
        Release R(string title, string artist)
        {
            var r = Build.Release(title, artist, groupId: "g:" + title);
            r.Copies.Add(Build.Copy());
            r.Plays.Add(new Play { PlayedAt = now.AddDays(-1) });
            return r;
        }
        var releases = new List<Release> { R("Kettle Pond", "Juniper Vale"), R("Down", "Broken Artist"), R("Gone", "Unknown Artist") };
        var wished = Build.Release("Orchard Weather", "Juniper Vale");
        var snapshot = new LibrarySnapshot(releases, LibraryTiles.Build(releases), [wished], 0, 85);

        var results = await discovery.MoreFromArtistsAsync(snapshot, now);

        Assert.Equal(ArtistLookupStatus.Failed, results.Single(r => r.Artist.Name == "Broken Artist").Status);
        Assert.Equal(ArtistLookupStatus.NotFound, results.Single(r => r.Artist.Name == "Unknown Artist").Status);
        var juniper = results.Single(r => r.Artist.Name == "Juniper Vale");
        Assert.Equal(ArtistLookupStatus.Found, juniper.Status);
        Assert.Equal(["Winter Light"], juniper.Missing.Select(a => a.Title)); // owned and wishlisted albums left out
    }

    private sealed class ScriptedMusicBrainz : IMusicBrainzClient
    {
        public LookupSource Source => LookupSource.MusicBrainz;
        public bool IsAvailable => true;
        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ReleaseCandidate>>([]);
        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken) => Task.FromResult<ReleaseDetails?>(null);

        public Task<IReadOnlyList<ArtistAlbum>?> GetArtistAlbumsAsync(string artistName, Guid? artistId, CancellationToken cancellationToken) => artistName switch
        {
            "Broken Artist" => throw new HttpRequestException("503"),
            "Juniper Vale" => Task.FromResult<IReadOnlyList<ArtistAlbum>?>([
                new ArtistAlbum("mb-group:1", "Kettle Pond", 1971),
                new ArtistAlbum("mb-group:2", "Orchard Weather", 1975),
                new ArtistAlbum("mb-group:3", "Winter Light", 1980)]),
            _ => Task.FromResult<IReadOnlyList<ArtistAlbum>?>(null),
        };
    }
}
