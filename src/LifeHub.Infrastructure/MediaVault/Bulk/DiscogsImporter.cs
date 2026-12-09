using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Bulk;

public enum ImportItemState
{
    /// <summary>Not in the library yet.</summary>
    New,
    /// <summary>The release (or another pressing of it) is owned: importing adds another copy.</summary>
    AddsCopy,
    /// <summary>This exact Discogs collection item was imported before: skipped.</summary>
    AlreadyImported,
}

public sealed record ImportItem(DiscogsCollectionItem Item, ImportItemState State);

public sealed record ImportProgress(int Done, int Total, string? Current, int Failed);

public sealed record ImportSummary(int Added, int AddedAsCopies, IReadOnlyList<DiscogsCollectionItem> Failed);

/// <summary>
/// Imports the owner's Discogs collection. It first shows every item with what importing it would
/// do; only the items the owner leaves ticked are added, each through <see cref="LibraryWriter"/>.
/// </summary>
public sealed class DiscogsImporter(IDiscogsClient discogs, LibraryWriter writer, IDbContextFactory<LifeHubDbContext> dbFactory)
{
    public bool CanImport => discogs.HasToken && !string.IsNullOrWhiteSpace(discogs.ConfiguredUsername);

    public string? Username => discogs.ConfiguredUsername;

    public async Task<IReadOnlyList<ImportItem>> PreviewAsync(CancellationToken cancellationToken = default)
    {
        if (!CanImport) return [];
        var items = new List<DiscogsCollectionItem>();
        var page = 1;
        DiscogsCollectionPage result;
        do
        {
            result = await discogs.GetCollectionAsync(discogs.ConfiguredUsername!, page++, cancellationToken);
            items.AddRange(result.Items);
        }
        while (result.Page < result.Pages && page <= 100);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var instanceIds = items.Select(i => i.InstanceId).ToList();
        var imported = (await db.Copies.Where(c => c.DiscogsInstanceId != null && instanceIds.Contains(c.DiscogsInstanceId.Value))
            .Select(c => c.DiscogsInstanceId!.Value).ToListAsync(cancellationToken)).ToHashSet();

        var preview = new List<ImportItem>(items.Count);
        foreach (var item in items)
        {
            if (imported.Contains(item.InstanceId))
            {
                preview.Add(new ImportItem(item, ImportItemState.AlreadyImported));
                continue;
            }
            var c = item.Release;
            var owned = await writer.CheckOwnershipAsync(new IncomingRelease(c.DiscogsReleaseId, c.MusicBrainzReleaseId, c.GroupId), cancellationToken);
            preview.Add(new ImportItem(item, owned.Kind == OwnershipKind.New ? ImportItemState.New : ImportItemState.AddsCopy));
        }
        return preview;
    }

    public async Task<ImportSummary> ImportAsync(IReadOnlyList<DiscogsCollectionItem> chosen, IProgress<ImportProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var added = 0;
        var asCopies = 0;
        var failed = new List<DiscogsCollectionItem>();
        for (var i = 0; i < chosen.Count; i++)
        {
            var item = chosen[i];
            progress?.Report(new ImportProgress(i, chosen.Count, $"{item.Release.ArtistDisplay} – {item.Release.Title}", failed.Count));
            try
            {
                var details = await discogs.GetDetailsAsync(item.Release.SourceId, cancellationToken);
                if (details is null) { failed.Add(item); continue; }
                var result = await writer.AddCopyAsync(details, new CopyDraft
                {
                    MediaCondition = item.MediaCondition,
                    SleeveCondition = item.SleeveCondition,
                    Notes = item.Notes,
                    Source = CopySource.DiscogsImport,
                    DiscogsInstanceId = item.InstanceId,
                    PurchaseDate = item.DateAdded is { } d ? DateOnly.FromDateTime(d) : null,
                }, cancellationToken);
                added++;
                if (result.AddedAnotherCopy) asCopies++;
            }
            catch (HttpRequestException)
            {
                failed.Add(item);
            }
        }
        progress?.Report(new ImportProgress(chosen.Count, chosen.Count, null, failed.Count));
        return new ImportSummary(added, asCopies, failed);
    }
}
