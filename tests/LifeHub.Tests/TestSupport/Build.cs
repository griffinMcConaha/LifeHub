using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Tests.TestSupport;

/// <summary>Small builders so tests read like the scenario they check.</summary>
public static class Build
{
    public static Release Release(string title, string artist = "Test Artist", string? groupId = null, int? discogsId = null)
    {
        var release = new Release { Title = title, GroupId = groupId, DiscogsReleaseId = discogsId, CreatedAt = new DateTime(2026, 1, 1) };
        release.Artists.Add(new ReleaseArtist { Release = release, Artist = new Artist { Name = artist, SortName = artist } });
        return release;
    }

    public static Medium Medium(int number, string format, params (string Position, int? Seconds)[] tracks)
    {
        var m = new Medium { Number = number, Format = format };
        var seq = 0;
        foreach (var (pos, secs) in tracks)
        {
            var side = char.IsLetter(pos[0]) ? pos[..1] : null;
            m.Tracks.Add(new Track { Position = pos, Title = $"Track {pos}", LengthSeconds = secs, Side = side, Sequence = seq++ });
        }
        var sides = m.Tracks.Select(t => t.Side).OfType<string>().Distinct().ToList();
        m.SideNames = sides.Count > 0 ? string.Join(',', sides) : null;
        return m;
    }

    public static Copy Copy(MediaCondition? media = MediaCondition.VeryGoodPlus, SleeveCondition? sleeve = SleeveCondition.VeryGoodPlus, DateTime? added = null) =>
        new() { MediaCondition = media, SleeveCondition = sleeve, AddedAt = added ?? new DateTime(2026, 2, 1) };

    public static ReleaseDetails Details(
        string title,
        string artist = "The Lantern Choir",
        LookupSource source = LookupSource.Discogs,
        string sourceId = "1001",
        string? groupId = "discogs-master:500",
        params IdentifierInfo[] identifiers) => new()
    {
        Summary = new ReleaseCandidate
        {
            Source = source,
            SourceId = sourceId,
            Title = title,
            ArtistDisplay = artist,
            GroupId = groupId,
            Format = ReleaseFormat.Vinyl,
            Year = 1979,
        },
        Artists = [new ArtistCredit(artist, null, null, source == LookupSource.Discogs ? 77 : null)],
        Genres = ["Rock"],
        Identifiers = identifiers,
        Media = [new MediumInfo(1, "LP", [new TrackInfo("A1", "Opening", 241), new TrackInfo("B1", "Closing", 300)])],
        CoverLargeUrl = new Uri("https://example.invalid/cover.jpg"),
    };
}
