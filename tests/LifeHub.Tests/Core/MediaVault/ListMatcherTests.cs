using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class ListMatcherTests
{
    private static ReleaseCandidate Candidate(string id, string title = "Harbour Lights", string artist = "The Lantern Choir") => new()
    {
        Source = LookupSource.Discogs, SourceId = id, Title = title, ArtistDisplay = artist,
    };

    private static readonly ListLine Line = ListParser.ParseLine(1, "Lantern Choir – Harbour Lights");

    [Fact]
    public void Owned_albums_are_found_loosely_by_artist_and_title()
    {
        var owned = Build.Release("Harbour Lights", "The Lantern Choir");
        owned.Copies.Add(Build.Copy());
        var found = ListMatcher.FindOwned(Line, [owned]);
        Assert.Same(owned, found);
        Assert.Equal(ListMatchKind.InLibrary, ListMatcher.Classify(Line, found, []).Kind);
    }

    [Fact]
    public void Wishlist_only_releases_are_not_in_the_library()
    {
        var wanted = Build.Release("Harbour Lights", "The Lantern Choir");
        Assert.Null(ListMatcher.FindOwned(Line, [wanted]));
    }

    [Fact]
    public void One_relevant_result_is_a_single_match()
    {
        var match = ListMatcher.Classify(Line, null, [Candidate("1"), Candidate("9", title: "Harbour Lights Live")]);
        Assert.Equal(ListMatchKind.OneMatch, match.Kind);
        Assert.Equal("1 match", match.Label);
    }

    [Fact]
    public void Several_relevant_results_are_several_pressings()
    {
        var match = ListMatcher.Classify(Line, null, [Candidate("1"), Candidate("2"), Candidate("3")]);
        Assert.Equal(ListMatchKind.SeveralPressings, match.Kind);
        Assert.Equal("3 pressings", match.Label);
    }

    [Fact]
    public void Irrelevant_results_mean_no_match()
    {
        var match = ListMatcher.Classify(Line, null, [Candidate("1", title: "Something Else")]);
        Assert.Equal(ListMatchKind.NoMatch, match.Kind);
    }

    [Fact]
    public void Unreadable_lines_are_reported_as_such()
    {
        var match = ListMatcher.Classify(ListParser.ParseLine(1, "no separator here"), null, []);
        Assert.Equal(ListMatchKind.Unreadable, match.Kind);
    }
}
