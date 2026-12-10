using System.Text.Json;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.MediaVault.Library;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class CoverChoiceTests
{
    private static readonly Guid Mbid = Guid.Parse("a58f4eb2-9829-37d5-b46c-e8163038e0f5");
    private static readonly Uri DiscogsImage = new("https://i.discogs.com/front.jpg");
    private static readonly Uri Caa1200 = new($"https://coverartarchive.org/release/{Mbid}/front-1200");
    private static readonly Uri Caa500 = new($"https://coverartarchive.org/release/{Mbid}/front-500");

    private static ReleaseDetails FromDiscogs(int id = 1174296) => new()
    {
        Summary = new ReleaseCandidate { Source = LookupSource.Discogs, SourceId = id.ToString(System.Globalization.CultureInfo.InvariantCulture), Title = "T", ArtistDisplay = "A" },
        CoverLargeUrl = DiscogsImage,
    };

    [Fact]
    public async Task A_discogs_release_linked_on_musicbrainz_uses_the_cover_art_archive()
    {
        var choice = await CoverUpgrade.ChooseAsync(FromDiscogs(), new Scripted { Linked = Mbid, HasFront = true }, default);

        Assert.Equal(new CoverChoice(Caa1200, Caa500, Mbid), choice);
    }

    [Fact]
    public async Task Without_a_front_cover_on_musicbrainz_the_discogs_image_stays_but_the_link_is_kept()
    {
        var choice = await CoverUpgrade.ChooseAsync(FromDiscogs(), new Scripted { Linked = Mbid, HasFront = false }, default);

        Assert.Equal(new CoverChoice(DiscogsImage, null, Mbid), choice);
    }

    [Fact]
    public async Task Unlinked_or_unreachable_musicbrainz_falls_back_to_discogs()
    {
        Assert.Equal(new CoverChoice(DiscogsImage, null, null), await CoverUpgrade.ChooseAsync(FromDiscogs(), new Scripted(), default));
        Assert.Equal(new CoverChoice(DiscogsImage, null, null), await CoverUpgrade.ChooseAsync(FromDiscogs(), new Scripted { Down = true }, default));
        Assert.Equal(new CoverChoice(DiscogsImage, null, null), await CoverUpgrade.ChooseAsync(FromDiscogs(), null, default));
    }

    [Fact]
    public void A_url_lookup_gives_its_one_linked_release()
    {
        using var one = JsonDocument.Parse($$"""{ "resource": "https://www.discogs.com/release/1", "relations": [ { "type": "discogs", "release": { "id": "{{Mbid}}" } } ] }""");
        using var two = JsonDocument.Parse($$"""{ "relations": [ { "release": { "id": "{{Mbid}}" } }, { "release": { "id": "{{Guid.NewGuid()}}" } } ] }""");
        using var none = JsonDocument.Parse("""{ "resource": "x" }""");

        Assert.Equal(Mbid, MusicBrainzClient.LinkedRelease(one.RootElement));
        Assert.Null(MusicBrainzClient.LinkedRelease(two.RootElement)); // ambiguous: no guessing
        Assert.Null(MusicBrainzClient.LinkedRelease(none.RootElement));
    }

    private sealed class Scripted : IMusicBrainzClient
    {
        public Guid? Linked { get; init; }
        public bool HasFront { get; init; }
        public bool Down { get; init; }
        public LookupSource Source => LookupSource.MusicBrainz;
        public bool IsAvailable => true;
        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ReleaseCandidate>>([]);
        public Task<IReadOnlyList<ArtistAlbum>?> GetArtistAlbumsAsync(string artistName, Guid? artistId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ArtistAlbum>?>(null);

        public Task<Guid?> FindReleaseByDiscogsIdAsync(int discogsReleaseId, CancellationToken cancellationToken) =>
            Down ? throw new HttpRequestException("503") : Task.FromResult(Linked);

        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken) => Task.FromResult<ReleaseDetails?>(new ReleaseDetails
        {
            Summary = new ReleaseCandidate { Source = LookupSource.MusicBrainz, SourceId = sourceId, Title = "T", ArtistDisplay = "A" },
            CoverLargeUrl = HasFront ? Caa1200 : null,
            CoverThumbnailUrl = HasFront ? Caa500 : null,
        });
    }
}
