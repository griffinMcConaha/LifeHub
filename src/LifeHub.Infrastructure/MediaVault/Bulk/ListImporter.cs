using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Lookup;

namespace LifeHub.Infrastructure.MediaVault.Bulk;

/// <summary>Resolves a pasted "Artist – Title" list line by line: library first, then a search.</summary>
public sealed class ListImporter(LookupCoordinator lookup, LibraryQueries queries)
{
    public async Task<IReadOnlyList<ListMatch>> ResolveAsync(string text, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var lines = ListParser.Parse(text);
        var library = (await queries.LoadAsync(cancellationToken)).Releases;
        var results = new List<ListMatch>(lines.Count);
        foreach (var line in lines)
        {
            var owned = ListMatcher.FindOwned(line, library);
            IReadOnlyList<ReleaseCandidate> found = [];
            if (line.IsValid)
            {
                var matches = await lookup.SearchAsync(new LookupQuery(LookupKind.Text, $"{line.Artist} {line.Title}"), _ => { }, cancellationToken);
                // One row per pressing: prefer the Discogs entry when both sources list it.
                found = matches.Select(m => m.Candidate).Where(c => c.Source == LookupSource.Discogs).ToList() is { Count: > 0 } discogs
                    ? discogs
                    : matches.Select(m => m.Candidate).ToList();
            }
            results.Add(ListMatcher.Classify(line, owned, found));
            progress?.Report(results.Count);
        }
        return results;
    }
}
