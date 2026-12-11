using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Web.MediaVault;

namespace LifeHub.Tests.Web;

public sealed class AddFlowKindTests
{
    private static LookupMatch Match(string id, MediaType kind, LookupSource source) => new(
        new ReleaseCandidate { Source = source, SourceId = id, Title = "Harbor Lights", ArtistDisplay = "x", MediaType = kind },
        new OwnershipResult(OwnershipKind.New, null));

    private static readonly IReadOnlyList<LookupMatch> Results =
    [
        Match("m1", MediaType.Music, LookupSource.MusicBrainz),
        Match("m2", MediaType.Music, LookupSource.Discogs),
        Match("b1", MediaType.Book, LookupSource.OpenLibrary),
        Match("f1", MediaType.Movie, LookupSource.Tmdb),
    ];

    [Fact]
    public void Kinds_are_counted_in_a_fixed_order()
    {
        Assert.Equal([(MediaType.Music, 2), (MediaType.Book, 1), (MediaType.Movie, 1)], AddFlow.Kinds(Results));
        Assert.Equal("Films & TV", AddFlow.KindLabel(MediaType.Movie));
    }

    [Fact]
    public void A_kind_shows_only_its_results_and_none_shows_all()
    {
        Assert.Equal(["f1"], AddFlow.OfKind(Results, MediaType.Movie).Select(m => m.Candidate.SourceId));
        Assert.Same(Results, AddFlow.OfKind(Results, null));
        Assert.Empty(AddFlow.OfKind(Results, MediaType.Game));
    }
}
