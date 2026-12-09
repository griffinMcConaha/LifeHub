using System.Globalization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>
/// A summed length. Tracks with no known length are left out, so the total is a lower bound
/// whenever any were missing (<see cref="IsMinimum"/>).
/// </summary>
public readonly record struct LengthSum(int Seconds, int KnownTracks, int UnknownTracks)
{
    public bool IsMinimum => UnknownTracks > 0;
    public bool HasAny => KnownTracks > 0;

    public static LengthSum Of(IEnumerable<Track> tracks)
    {
        var seconds = 0;
        var known = 0;
        var unknown = 0;
        foreach (var t in tracks)
        {
            if (t.LengthSeconds is { } s) { seconds += s; known++; }
            else unknown++;
        }
        return new LengthSum(seconds, known, unknown);
    }

    /// <summary>"58:33", "1:12:05", "at least 41:10", or "—" when nothing is known.</summary>
    public string Display => !HasAny ? "—" : IsMinimum ? $"at least {Lengths.Format(Seconds)}" : Lengths.Format(Seconds);
}

public sealed record SideLength(string Name, LengthSum Length, int TrackCount);

public sealed record MediumLength(int Number, string Format, LengthSum Length, IReadOnlyList<SideLength> Sides, int TrackCount);

/// <summary>Everything the tracklist header shows. Computed, never stored.</summary>
public sealed record ReleaseLengthSummary(LengthSum Total, int TrackCount, IReadOnlyList<MediumLength> Media)
{
    public int SideCount => Media.Sum(m => m.Sides.Count);

    /// <summary>"2 × LP", "CD", "3 × 7\"".</summary>
    public string MediaDisplay
    {
        get
        {
            if (Media.Count == 0) return "";
            var formats = Media.GroupBy(m => m.Format).Select(g => g.Count() > 1 ? $"{g.Count()} × {g.Key}" : g.Key);
            return string.Join(" + ", formats);
        }
    }

    /// <summary>"58:33 · 13 tracks · 2 × LP · 4 sides".</summary>
    public string HeaderDisplay
    {
        get
        {
            var parts = new List<string>();
            if (Total.HasAny) parts.Add(Total.Display);
            parts.Add(TrackCount == 1 ? "1 track" : $"{TrackCount} tracks");
            if (MediaDisplay.Length > 0) parts.Add(MediaDisplay);
            if (SideCount > 0) parts.Add(SideCount == 1 ? "1 side" : $"{SideCount} sides");
            return string.Join(" · ", parts);
        }
    }
}

public static class Lengths
{
    public static ReleaseLengthSummary Summarize(Release release)
    {
        ArgumentNullException.ThrowIfNull(release);
        var media = release.Media.OrderBy(m => m.Number).Select(Summarize).ToList();
        var allTracks = release.Media.SelectMany(m => m.Tracks).ToList();
        return new ReleaseLengthSummary(LengthSum.Of(allTracks), allTracks.Count, media);
    }

    public static MediumLength Summarize(Medium medium)
    {
        ArgumentNullException.ThrowIfNull(medium);
        var tracks = medium.Tracks.OrderBy(t => t.Sequence).ToList();
        // Side order comes from SideNames when present, else from the tracks themselves.
        var sideOrder = medium.Sides.Count > 0
            ? medium.Sides.ToList()
            : tracks.Where(t => t.Side is not null).Select(t => t.Side!).Distinct().ToList();
        var sides = sideOrder
            .Select(side =>
            {
                var onSide = tracks.Where(t => string.Equals(t.Side, side, StringComparison.OrdinalIgnoreCase)).ToList();
                return new SideLength(side, LengthSum.Of(onSide), onSide.Count);
            })
            .ToList();
        return new MediumLength(medium.Number, medium.Format, LengthSum.Of(tracks), sides, tracks.Count);
    }

    /// <summary>"4:05", "58:33", "1:02:09". Null → "—".</summary>
    public static string Format(int? seconds)
    {
        if (seconds is null) return "—";
        var ts = TimeSpan.FromSeconds(seconds.Value);
        return ts.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{ts.Minutes}:{ts.Seconds:00}");
    }

    /// <summary>Accepts "4:05", "1:02:09" or a number of seconds. Returns null when it can't tell.</summary>
    public static int? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Trim().Split(':');
        var total = 0;
        foreach (var p in parts)
        {
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
            total = total * 60 + n;
        }
        return total > 0 ? total : null;
    }
}
