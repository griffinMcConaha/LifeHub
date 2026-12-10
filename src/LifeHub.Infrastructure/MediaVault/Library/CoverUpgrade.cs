using System.Globalization;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>Where to download a cover from. The thumbnail is null when the large image doubles as it.</summary>
public sealed record CoverChoice(Uri Large, Uri? Thumbnail, Guid? MusicBrainzReleaseId);

public sealed record CoverUpgradeResult(int Checked, int Replaced, int FromCoverArtArchive, int Failed);

/// <summary>
/// Picks the sharpest cover for a release. Discogs serves 600 px at most, so for a Discogs release
/// we look for the MusicBrainz release that links to it and use the Cover Art Archive (1200 px,
/// with a 500 px tile image) when it has a front cover. Otherwise the Discogs image is kept.
/// </summary>
public sealed partial class CoverUpgrade(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IMusicBrainzClient musicBrainz,
    IDiscogsClient discogs,
    IImageFetcher images,
    IMediaStorage storage,
    ILogger<CoverUpgrade> logger)
{
    public static async Task<CoverChoice?> ChooseAsync(ReleaseDetails details, IMusicBrainzClient? musicBrainz, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(details);
        var fallback = (details.CoverLargeUrl ?? details.CoverThumbnailUrl) is { } large
            ? new CoverChoice(large, details.CoverThumbnailUrl is { } t && t != large ? t : null, details.MusicBrainzReleaseId)
            : null;
        if (details.Summary.Source == LookupSource.MusicBrainz || musicBrainz is null) return fallback;

        try
        {
            var mbid = details.MusicBrainzReleaseId
                ?? ((details.DiscogsReleaseId ?? details.Summary.DiscogsReleaseId) is { } d ? await musicBrainz.FindReleaseByDiscogsIdAsync(d, ct) : null);
            if (mbid is null) return fallback;
            var mb = await musicBrainz.GetDetailsAsync(mbid.Value.ToString(), ct);
            if (mb?.CoverLargeUrl is { } caa) return new CoverChoice(caa, mb.CoverThumbnailUrl, mbid);
            return fallback is null ? null : fallback with { MusicBrainzReleaseId = mbid };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // MusicBrainz being down never costs the record its Discogs cover.
            return fallback;
        }
    }

    /// <summary>Downloads the best available cover for every record that has a source, replacing the stored one.</summary>
    public async Task<CoverUpgradeResult> UpgradeAllAsync(CancellationToken cancellationToken = default)
    {
        List<int> ids;
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            ids = await db.Releases
                .Where(r => !r.IsSample && (r.DiscogsReleaseId != null || r.MusicBrainzReleaseId != null))
                .OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(cancellationToken);
        }

        int replaced = 0, fromCaa = 0, failed = 0;
        foreach (var id in ids)
        {
            switch (await UpgradeAsync(id, cancellationToken))
            {
                case true: replaced++; fromCaa++; break;
                case false: replaced++; break;
                case null: failed++; break;
            }
        }
        LogRun(logger, ids.Count, replaced, fromCaa, failed);
        return new CoverUpgradeResult(ids.Count, replaced, fromCaa, failed);
    }

    /// <summary>True: replaced from the Cover Art Archive. False: replaced from Discogs. Null: nothing usable.</summary>
    private async Task<bool?> UpgradeAsync(int releaseId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var release = await db.Releases.FirstAsync(r => r.Id == releaseId, ct);
        try
        {
            CoverChoice? choice = null;
            if (release.MusicBrainzReleaseId is { } known && await musicBrainz.GetDetailsAsync(known.ToString(), ct) is { CoverLargeUrl: not null } mbDetails)
                choice = await ChooseAsync(mbDetails, musicBrainz, ct);
            if (choice is null && release.DiscogsReleaseId is { } d && discogs.IsAvailable
                && await discogs.GetDetailsAsync(d.ToString(CultureInfo.InvariantCulture), ct) is { } dDetails)
                choice = await ChooseAsync(dDetails with { MusicBrainzReleaseId = release.MusicBrainzReleaseId }, musicBrainz, ct);
            if (choice is null) return null;

            var large = await images.FetchAsync(choice.Large, ct);
            if (large is null) return null;
            var thumb = choice.Thumbnail is { } t ? await images.FetchAsync(t, ct) : null;

            var old = release.CoverPath;
            release.CoverPath = await storage.SaveCoverAsync(release.Id, large, thumb, ct);
            release.MusicBrainzReleaseId ??= choice.MusicBrainzReleaseId;
            await db.SaveChangesAsync(ct);
            if (old is not null && old != release.CoverPath) await storage.DeleteAsync(old, ct);
            return choice.Large.Host.EndsWith("coverartarchive.org", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogFailed(logger, releaseId, ex.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cover refresh: {Checked} records, {Replaced} replaced ({FromCaa} from Cover Art Archive), {Failed} failed")]
    private static partial void LogRun(ILogger logger, int @checked, int replaced, int fromCaa, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover refresh for release {ReleaseId} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, int releaseId, string error);
}
