using System.Text.Json;
using System.Text.Json.Serialization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Export;

/// <summary>
/// Full, human-readable export of the collection: releases with their discs and tracks, every
/// copy, every play, the wishlist and favourite tracks. Only stored facts are written; counts,
/// values and "last played" are left for whoever reads it to work out.
/// Photos and covers are files, so they're referenced by path, not embedded.
/// </summary>
public static class CollectionJson
{
    public const string FormatName = "lifehub-mediavault-export";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write(IEnumerable<Release> releases, IReadOnlySet<int> favoriteTrackIds, DateTime exportedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(releases);
        ArgumentNullException.ThrowIfNull(favoriteTrackIds);
        var doc = new ExportDocument(
            FormatName, FormatVersion, exportedAtUtc,
            releases.OrderBy(r => r.ArtistDisplay, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
                .Select(r => Map(r, favoriteTrackIds)).ToList());
        return JsonSerializer.Serialize(doc, Options);
    }

    private static ReleaseDto Map(Release r, IReadOnlySet<int> favorites) => new(
        r.Id, r.Title, r.Artists.OrderBy(a => a.Order).Select(a => new ArtistDto(a.Artist?.Name ?? "", a.Role)).ToList(),
        r.MediaType, r.Format, r.Platform, r.Year, r.Country, r.LabelName, r.CatalogNumber, r.Barcode,
        r.MusicBrainzReleaseId, r.DiscogsReleaseId, r.GroupId, r.CoverPath, r.Notes,
        r.Genres.Select(g => g.Genre?.Name).OfType<string>().ToList(),
        r.Identifiers.Select(i => new IdentifierDto(i.Type, i.Value, i.Description)).ToList(),
        r.Media.OrderBy(m => m.Number).Select(m => new MediumDto(m.Number, m.Format,
            m.Tracks.OrderBy(t => t.Sequence).Select(t => new TrackDto(t.Position, t.Title, t.LengthSeconds, favorites.Contains(t.Id) ? true : null)).ToList())).ToList(),
        r.Copies.OrderBy(c => c.AddedAt).Select(c => new CopyDto(c.Id, c.MediaCondition, c.SleeveCondition, c.GradingNotes, c.Shelf,
            c.PurchaseDate, c.PricePaid, c.Store, c.Rating, c.Notes, c.Source, c.AddedAt, c.DiscogsInstanceId,
            c.SleevePhotoPath, c.LabelPhotoPath, c.RunoutPhotoPath,
            c.Loans.OrderBy(l => l.LentOn).ThenBy(l => l.Id).Select(l => new LoanDto(l.Borrower, l.LentOn, l.DueBack, l.ReturnedOn, l.Notes)).ToList(),
            c.Acquired)).ToList(),
        r.Plays.OrderBy(p => p.PlayedAt).Select(p => new PlayDto(p.PlayedAt, p.Source, p.CopyId)).ToList(),
        r.WishlistEntries.OrderBy(w => w.AddedAt).Select(w => new WishlistDto(w.Priority, w.AddedAt, w.BoughtAt)).ToList());

    public sealed record ExportDocument(string Format, int Version, DateTime ExportedAt, IReadOnlyList<ReleaseDto> Releases);
    public sealed record ArtistDto(string Name, ArtistRole Role);
    public sealed record IdentifierDto(IdentifierType Type, string Value, string? Description);
    public sealed record TrackDto(string Position, string Title, int? LengthSeconds, bool? Favorite);
    public sealed record MediumDto(int Number, string Format, IReadOnlyList<TrackDto> Tracks);
    public sealed record CopyDto(int Id, MediaCondition? MediaGrade, SleeveCondition? SleeveGrade, string? GradingNotes, string? Shelf,
        DateOnly? PurchaseDate, decimal? PricePaid, string? Store, int? Rating, string? Notes, CopySource Source, DateTime AddedAt,
        int? DiscogsInstanceId, string? SleevePhoto, string? LabelPhoto, string? RunoutPhoto, IReadOnlyList<LoanDto> Loans,
        Acquisition? Acquired = null);
    public sealed record LoanDto(string Borrower, DateOnly LentOn, DateOnly? DueBack, DateOnly? ReturnedOn, string? Notes);
    public sealed record PlayDto(DateTime PlayedAt, PlaySource Source, int? CopyId);
    public sealed record WishlistDto(WishlistPriority Priority, DateTime AddedAt, DateTime? BoughtAt);
    public sealed record ReleaseDto(int Id, string Title, IReadOnlyList<ArtistDto> Artists, MediaType MediaType, ReleaseFormat Format,
        string? Platform, int? Year, string? Country, string? Label, string? CatalogNumber, string? Barcode,
        Guid? MusicBrainzReleaseId, int? DiscogsReleaseId, string? GroupId, string? Cover, string? Notes,
        IReadOnlyList<string> Genres, IReadOnlyList<IdentifierDto> Identifiers, IReadOnlyList<MediumDto> Media,
        IReadOnlyList<CopyDto> Copies, IReadOnlyList<PlayDto> Plays, IReadOnlyList<WishlistDto> Wishlist);
}
