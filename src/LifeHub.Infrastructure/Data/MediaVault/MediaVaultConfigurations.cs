using LifeHub.Core.MediaVault.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.MediaVault;

// Tables are prefixed "mv_" so later modules (Finance, LifeOS) can share the database cleanly.
// Enums are stored as text: readable in psql and safe to reorder.

internal sealed class ArtistConfiguration : IEntityTypeConfiguration<Artist>
{
    public void Configure(EntityTypeBuilder<Artist> b)
    {
        b.ToTable("mv_artists");
        b.Property(x => x.Name).HasMaxLength(400);
        b.Property(x => x.SortName).HasMaxLength(400);
        b.HasIndex(x => x.MusicBrainzId);
        b.HasIndex(x => x.DiscogsId);
        b.HasIndex(x => x.Name);
    }
}

internal sealed class ReleaseConfiguration : IEntityTypeConfiguration<Release>
{
    public void Configure(EntityTypeBuilder<Release> b)
    {
        b.ToTable("mv_releases");
        b.Property(x => x.Title).HasMaxLength(500);
        b.Property(x => x.MediaType).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Format).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Platform).HasMaxLength(60);
        b.Property(x => x.Country).HasMaxLength(60);
        b.Property(x => x.LabelName).HasMaxLength(300);
        b.Property(x => x.CatalogNumber).HasMaxLength(120);
        b.Property(x => x.Barcode).HasMaxLength(40);
        b.Property(x => x.CoverPath).HasMaxLength(300);
        b.Property(x => x.GroupId).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Ignore(x => x.GroupKey);
        b.Ignore(x => x.ArtistDisplay);
        b.HasIndex(x => x.GroupId);
        b.HasIndex(x => x.DiscogsReleaseId);
        b.HasIndex(x => x.MusicBrainzReleaseId);
        b.HasIndex(x => x.Barcode);
    }
}

internal sealed class ReleaseArtistConfiguration : IEntityTypeConfiguration<ReleaseArtist>
{
    public void Configure(EntityTypeBuilder<ReleaseArtist> b)
    {
        b.ToTable("mv_release_artists");
        b.HasKey(x => new { x.ReleaseId, x.ArtistId, x.Role });
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.HasOne(x => x.Release).WithMany(r => r.Artists).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Artist).WithMany(a => a.Releases).HasForeignKey(x => x.ArtistId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> b)
    {
        b.ToTable("mv_genres");
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class ReleaseGenreConfiguration : IEntityTypeConfiguration<ReleaseGenre>
{
    public void Configure(EntityTypeBuilder<ReleaseGenre> b)
    {
        b.ToTable("mv_release_genres");
        b.HasKey(x => new { x.ReleaseId, x.GenreId });
        b.HasOne(x => x.Release).WithMany(r => r.Genres).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Genre).WithMany(g => g.Releases).HasForeignKey(x => x.GenreId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ReleaseIdentifierConfiguration : IEntityTypeConfiguration<ReleaseIdentifier>
{
    public void Configure(EntityTypeBuilder<ReleaseIdentifier> b)
    {
        b.ToTable("mv_release_identifiers");
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Value).HasMaxLength(300);
        b.Property(x => x.Description).HasMaxLength(300);
        b.HasOne(x => x.Release).WithMany(r => r.Identifiers).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MediumConfiguration : IEntityTypeConfiguration<Medium>
{
    public void Configure(EntityTypeBuilder<Medium> b)
    {
        b.ToTable("mv_media");
        b.Property(x => x.Format).HasMaxLength(30);
        b.Property(x => x.SideNames).HasMaxLength(40);
        b.Ignore(x => x.Sides);
        b.HasOne(x => x.Release).WithMany(r => r.Media).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TrackConfiguration : IEntityTypeConfiguration<Track>
{
    public void Configure(EntityTypeBuilder<Track> b)
    {
        b.ToTable("mv_tracks");
        b.Property(x => x.Position).HasMaxLength(20);
        b.Property(x => x.Side).HasMaxLength(10);
        b.Property(x => x.Title).HasMaxLength(500);
        b.HasOne(x => x.Medium).WithMany(m => m.Tracks).HasForeignKey(x => x.MediumId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CopyConfiguration : IEntityTypeConfiguration<Copy>
{
    public void Configure(EntityTypeBuilder<Copy> b)
    {
        b.ToTable("mv_copies");
        b.Property(x => x.MediaCondition).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.SleeveCondition).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Acquired).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.GradingNotes).HasMaxLength(2000);
        b.Property(x => x.Shelf).HasMaxLength(100);
        b.Property(x => x.Store).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.PricePaid).HasPrecision(10, 2);
        b.Property(x => x.SleevePhotoPath).HasMaxLength(300);
        b.Property(x => x.LabelPhotoPath).HasMaxLength(300);
        b.Property(x => x.RunoutPhotoPath).HasMaxLength(300);
        b.Ignore(x => x.NeedsGrading);
        b.Ignore(x => x.CurrentLoan);
        b.HasOne(x => x.Release).WithMany(r => r.Copies).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.ShelfSession).WithMany(s => s.Copies).HasForeignKey(x => x.ShelfSessionId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.DiscogsInstanceId);
    }
}

internal sealed class CopyLoanConfiguration : IEntityTypeConfiguration<CopyLoan>
{
    public void Configure(EntityTypeBuilder<CopyLoan> b)
    {
        b.ToTable("mv_copy_loans");
        b.Property(x => x.Borrower).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Ignore(x => x.IsOut);
        b.HasOne(x => x.Copy).WithMany(c => c.Loans).HasForeignKey(x => x.CopyId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CopyId, x.ReturnedOn });
    }
}

internal sealed class CopyRunoutReadingConfiguration : IEntityTypeConfiguration<CopyRunoutReading>
{
    public void Configure(EntityTypeBuilder<CopyRunoutReading> b)
    {
        b.ToTable("mv_copy_runout_readings");
        b.Property(x => x.Side).HasMaxLength(20);
        b.Property(x => x.Text).HasMaxLength(300);
        b.HasOne(x => x.Copy).WithMany(c => c.RunoutReadings).HasForeignKey(x => x.CopyId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.MatchedIdentifier).WithMany().HasForeignKey(x => x.MatchedIdentifierId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class PriceSnapshotConfiguration : IEntityTypeConfiguration<PriceSnapshot>
{
    public void Configure(EntityTypeBuilder<PriceSnapshot> b)
    {
        b.ToTable("mv_price_snapshots");
        b.Property(x => x.Source).HasMaxLength(40);
        b.Property(x => x.Condition).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.Low).HasPrecision(10, 2);
        b.Property(x => x.Suggested).HasPrecision(10, 2);
        b.Property(x => x.High).HasPrecision(10, 2);
        b.HasOne(x => x.Release).WithMany(r => r.PriceSnapshots).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ReleaseId, x.CheckedAt });
    }
}

internal sealed class WishlistEntryConfiguration : IEntityTypeConfiguration<WishlistEntry>
{
    public void Configure(EntityTypeBuilder<WishlistEntry> b)
    {
        b.ToTable("mv_wishlist");
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(10);
        b.Ignore(x => x.IsOpen);
        b.HasOne(x => x.Release).WithMany(r => r.WishlistEntries).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlayConfiguration : IEntityTypeConfiguration<Play>
{
    public void Configure(EntityTypeBuilder<Play> b)
    {
        b.ToTable("mv_plays");
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        b.HasOne(x => x.Release).WithMany(r => r.Plays).HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Copy).WithMany().HasForeignKey(x => x.CopyId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.PlayedAt);
    }
}

internal sealed class FavoriteTrackConfiguration : IEntityTypeConfiguration<FavoriteTrack>
{
    public void Configure(EntityTypeBuilder<FavoriteTrack> b)
    {
        b.ToTable("mv_favorite_tracks");
        b.HasKey(x => x.TrackId);
        b.HasOne(x => x.Track).WithMany().HasForeignKey(x => x.TrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MatchQueueEntryConfiguration : IEntityTypeConfiguration<MatchQueueEntry>
{
    public void Configure(EntityTypeBuilder<MatchQueueEntry> b)
    {
        b.ToTable("mv_match_queue");
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Value).HasMaxLength(500);
        b.Property(x => x.PhotoPath).HasMaxLength(300);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.SecondPhotoPath).HasMaxLength(300);
        b.Property(x => x.ReadSummary).HasMaxLength(500);
        b.Property(x => x.Suggestions).HasMaxLength(8000);
    }
}

internal sealed class ShelfSessionConfiguration : IEntityTypeConfiguration<ShelfSession>
{
    public void Configure(EntityTypeBuilder<ShelfSession> b)
    {
        b.ToTable("mv_shelf_sessions");
        b.Property(x => x.Shelf).HasMaxLength(100);
        b.Property(x => x.DefaultMediaCondition).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.DefaultSleeveCondition).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.IsActive);
    }
}

internal sealed class StreamedTrackConfiguration : IEntityTypeConfiguration<StreamedTrack>
{
    public void Configure(EntityTypeBuilder<StreamedTrack> b)
    {
        b.ToTable("mv_streamed_tracks");
        b.Property(x => x.SpotifyTrackId).HasMaxLength(64);
        b.Property(x => x.SpotifyAlbumId).HasMaxLength(64);
        b.Property(x => x.TrackName).HasMaxLength(500);
        b.Property(x => x.AlbumName).HasMaxLength(500);
        b.Property(x => x.ArtistName).HasMaxLength(500);
        // Spotify's recently-played list overlaps between syncs: the pair is the identity.
        b.HasIndex(x => new { x.SpotifyTrackId, x.PlayedAt }).IsUnique();
        b.HasIndex(x => x.PlayedAt);
        b.HasOne<Play>().WithMany().HasForeignKey(x => x.PlayId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class GamePlaytimeConfiguration : IEntityTypeConfiguration<GamePlaytime>
{
    public void Configure(EntityTypeBuilder<GamePlaytime> b)
    {
        b.ToTable("mv_game_playtime");
        b.Property(x => x.Name).HasMaxLength(500);
        b.HasIndex(x => new { x.SteamAppId, x.Date }).IsUnique();
        b.HasIndex(x => x.Date);
        b.HasOne<Play>().WithMany().HasForeignKey(x => x.PlayId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class SpotifyTopItemConfiguration : IEntityTypeConfiguration<SpotifyTopItem>
{
    public void Configure(EntityTypeBuilder<SpotifyTopItem> b)
    {
        b.ToTable("mv_spotify_top");
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Range).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.SpotifyId).HasMaxLength(64);
        b.Property(x => x.Name).HasMaxLength(500);
        b.Property(x => x.ArtistName).HasMaxLength(500);
        b.Property(x => x.AlbumName).HasMaxLength(500);
        b.Property(x => x.Genres).HasMaxLength(1000);
        b.HasIndex(x => new { x.Kind, x.Range, x.Rank }).IsUnique();
    }
}

internal sealed class SpotifySavedAlbumConfiguration : IEntityTypeConfiguration<SpotifySavedAlbum>
{
    public void Configure(EntityTypeBuilder<SpotifySavedAlbum> b)
    {
        b.ToTable("mv_spotify_saved_albums");
        b.Property(x => x.SpotifyAlbumId).HasMaxLength(64);
        b.Property(x => x.Name).HasMaxLength(500);
        b.Property(x => x.ArtistName).HasMaxLength(500);
        b.HasIndex(x => x.SpotifyAlbumId).IsUnique();
    }
}

internal sealed class CollectionTagConfiguration : IEntityTypeConfiguration<CollectionTag>
{
    public void Configure(EntityTypeBuilder<CollectionTag> b)
    {
        // No "mv_" prefix on purpose: every tap stamps LastTappedAt, and a write to an mv_ table
        // drops the shared library snapshot (LibraryCacheInterceptor). Stickers aren't part of it.
        b.ToTable("collection_tags");
        b.Property(x => x.Code).HasMaxLength(CollectionTag.MaxCodeLength);
        b.Property(x => x.Name).HasMaxLength(CollectionTag.MaxNameLength);
        b.Property(x => x.Collection).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.Code).IsUnique();
    }
}
