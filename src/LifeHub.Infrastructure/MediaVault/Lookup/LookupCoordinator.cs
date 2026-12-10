using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Lookup;

public enum SourceState
{
    Searching,
    Found,
    NothingFound,
    /// <summary>Not configured (e.g. no Discogs token). The UI says how to turn it on.</summary>
    Unavailable,
    Failed,
}

public sealed record SourceStatus(LookupSource Source, SourceState State, int Count = 0, string? Message = null);

/// <summary>A candidate plus whether (and how) it's already in the library.</summary>
public sealed record LookupMatch(ReleaseCandidate Candidate, OwnershipResult Ownership);

/// <summary>
/// Runs one lookup against every metadata source at once and reports each source's progress as
/// it happens, so the add screen can show live status per source. It only collects candidates:
/// choosing one is always the owner's decision.
/// </summary>
public sealed partial class LookupCoordinator(IEnumerable<IMetadataSource> sources, Library.LibraryWriter writer, ILogger<LookupCoordinator> logger)
{
    private readonly IReadOnlyList<IMetadataSource> _sources = sources.OrderBy(s => s.Source).ToList();

    public IReadOnlyList<LookupSource> Sources => _sources.Select(s => s.Source).ToList();

    public async Task<IReadOnlyList<LookupMatch>> SearchAsync(LookupQuery query, Action<SourceStatus> progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(progress);

        var tasks = _sources.Select(async source =>
        {
            if (!source.IsAvailable)
            {
                progress(new SourceStatus(source.Source, SourceState.Unavailable, Message: UnavailableMessage(source.Source)));
                return (IReadOnlyList<ReleaseCandidate>)[];
            }
            progress(new SourceStatus(source.Source, SourceState.Searching));
            try
            {
                var found = await source.SearchAsync(query, cancellationToken);
                progress(new SourceStatus(source.Source, found.Count > 0 ? SourceState.Found : SourceState.NothingFound, found.Count));
                return found;
            }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                LogSourceFailed(logger, source.Source, ex);
                progress(new SourceStatus(source.Source, SourceState.Failed, Message: "Couldn't reach it just now."));
                return [];
            }
        }).ToList();

        var all = (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
        var matches = new List<LookupMatch>(all.Count);
        foreach (var c in Order(all))
        {
            var owned = await writer.CheckOwnershipAsync(new IncomingRelease(c.DiscogsReleaseId, c.MusicBrainzReleaseId, c.GroupId), cancellationToken);
            matches.Add(new LookupMatch(c, owned));
        }
        return matches;
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(ReleaseCandidate candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var source = _sources.FirstOrDefault(s => s.Source == candidate.Source);
        return source is null ? null : await source.GetDetailsAsync(candidate.SourceId, cancellationToken);
    }

    /// <summary>Album by album, then year, with Discogs (which carries runouts) before MusicBrainz for the same pressing.</summary>
    private static IEnumerable<ReleaseCandidate> Order(IEnumerable<ReleaseCandidate> all) => all
        .GroupBy(c => c.GroupId ?? c.Key)
        .SelectMany(g => g.OrderBy(c => c.Year ?? int.MaxValue).ThenBy(c => c.Country).ThenByDescending(c => c.Source == LookupSource.Discogs));

    private static string UnavailableMessage(LookupSource source) => source switch
    {
        LookupSource.Discogs => "Discogs needs your free personal token on the server to search. See Settings › Discogs.",
        LookupSource.Tmdb => "Films and TV need a free TMDB API read token on the server (deploy/secrets/tmdb_token).",
        _ => "Not configured.",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lookup against {Source} failed")]
    private static partial void LogSourceFailed(ILogger logger, LookupSource source, Exception exception);
}
