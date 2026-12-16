using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>Turns external release data into entities. Artist and genre reuse is the caller's job.</summary>
public static partial class ReleaseFactory
{
    public static Release Create(ReleaseDetails details, Func<ArtistCredit, Artist> artistFor, Func<string, Genre> genreFor, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(artistFor);
        ArgumentNullException.ThrowIfNull(genreFor);
        var s = details.Summary;

        var release = new Release
        {
            Title = s.Title,
            MediaType = s.MediaType,
            Format = s.Format,
            Platform = s.Platform,
            Year = s.Year,
            Country = s.Country,
            LabelName = s.LabelName,
            CatalogNumber = s.CatalogNumber,
            Barcode = s.Barcode ?? details.Identifiers.FirstOrDefault(i => i.Type == IdentifierType.Barcode)?.Value,
            MusicBrainzReleaseId = s.MusicBrainzReleaseId ?? details.MusicBrainzReleaseId,
            DiscogsReleaseId = s.DiscogsReleaseId ?? details.DiscogsReleaseId,
            GroupId = s.GroupId,
            Notes = details.Notes,
            CreatedAt = now,
        };

        var order = 0;
        foreach (var credit in details.Artists.DistinctBy(a => (a.Name, a.Role)))
        {
            release.Artists.Add(new ReleaseArtist { Release = release, Artist = artistFor(credit), Role = credit.Role, Order = order++ });
        }
        foreach (var name in details.Genres.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            release.Genres.Add(new ReleaseGenre { Release = release, Genre = genreFor(name) });
        }
        foreach (var id in details.Identifiers)
        {
            release.Identifiers.Add(new ReleaseIdentifier { Release = release, Type = id.Type, Value = id.Value, Description = id.Description });
        }
        foreach (var m in details.Media.OrderBy(m => m.Number))
        {
            var medium = new Medium { Release = release, Number = m.Number, Format = m.Format };
            var seq = 0;
            foreach (var t in m.Tracks)
            {
                medium.Tracks.Add(new Track
                {
                    Medium = medium,
                    Position = t.Position,
                    Side = SideOf(t.Position),
                    Title = t.Title,
                    LengthSeconds = t.LengthSeconds is > 0 ? t.LengthSeconds : null,
                    Sequence = seq++,
                });
            }
            var sides = medium.Tracks.Select(t => t.Side).OfType<string>().Distinct().ToList();
            medium.SideNames = sides.Count > 0 ? string.Join(',', sides) : null;
            release.Media.Add(medium);
        }
        return release;
    }

    /// <summary>"A1" → "A", "C3" → "C", "AA" → "AA" (7" flip side), "1" or "1-3" → null.</summary>
    public static string? SideOf(string? position)
    {
        if (string.IsNullOrWhiteSpace(position)) return null;
        var m = SidePrefix().Match(position.Trim());
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
    }

    /// <summary>"Beatles, The" style sort names when the source doesn't give one.</summary>
    public static string SortNameFor(string name)
    {
        var n = name.Trim();
        return n.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? $"{n[4..]}, {n[..3]}" : n;
    }

    [GeneratedRegex(@"^([A-Za-z]{1,2})\d*$")]
    private static partial Regex SidePrefix();
}
