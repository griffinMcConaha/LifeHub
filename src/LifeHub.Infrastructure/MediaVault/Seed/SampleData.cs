using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Seed;

/// <summary>
/// Sample records (flagged <see cref="Release.IsSample"/>) so a fresh install isn't empty.
/// Everything is fictional. Prices are labelled "Sample data", never passed off as Discogs.
/// </summary>
public sealed class SampleData(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IMediaStorage storage,
    TimeProvider clock,
    ILoggerFactory loggers)
{
    public const string PriceSource = "Sample data";

    private sealed record Seed(string Key, int? Rating, MediaCondition? Media, SleeveCondition? Sleeve, string Shelf, decimal? Paid, string? Store, params (int DaysAgo, PlaySource Source)[] Plays);

    private static readonly Seed[] Standard =
    [
        new("harbour-uk79", 5, MediaCondition.VeryGoodPlus, SleeveCondition.VeryGood, "Shelf 1", 32m, "Flashback Records", (118, PlaySource.Manual), (60, PlaySource.NfcTag), (300, PlaySource.Spotify)),
        new("salt-cd", 4, MediaCondition.NearMint, SleeveCondition.NearMint, "CD rack", 8m, "Oxfam Books & Music", (12, PlaySource.Spotify), (3, PlaySource.Manual)),
        new("kettle-lp", 5, MediaCondition.VeryGood, SleeveCondition.VeryGoodPlus, "Shelf 1", 40m, "Record fair", (200, PlaySource.Manual)),
        new("bluehours-61", 4, MediaCondition.GoodPlus, SleeveCondition.Good, "Shelf 2", 65m, "Online", (30, PlaySource.NfcTag), (9, PlaySource.Manual)),
        new("dockside-lp", 3, null, null, "Shelf 2", 6m, "Charity shop"),
    ];

    private static readonly Seed[] DemoExtras =
    [
        new("harbour-uk81", 4, MediaCondition.NearMint, SleeveCondition.VeryGoodPlus, "Shelf 1", 18m, "Online", (45, PlaySource.Manual)),
        new("salt-lp", 5, MediaCondition.Mint, SleeveCondition.NearMint, "Shelf 3", 27m, "Bandcamp", (5, PlaySource.Manual), (1, PlaySource.NfcTag)),
        new("satellite-cd", 3, MediaCondition.VeryGoodPlus, SleeveCondition.VeryGood, "CD rack", 4m, "Car boot sale"),
    ];

    /// <summary>Seeds once: only when the library is empty and sample data was never removed.</summary>
    public async Task EnsureSeededAsync(bool demo, CancellationToken cancellationToken = default)
    {
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            if (await db.Releases.AnyAsync(cancellationToken)) return;
            if (!demo && await db.AppSettings.AnyAsync(s => s.Key == SettingKeys.SampleDataRemoved, cancellationToken)) return;
        }
        await SeedAsync(demo, cancellationToken);
    }

    public async Task SeedAsync(bool demo, CancellationToken cancellationToken = default)
    {
        var writer = new LibraryWriter(dbFactory, storage, new FixtureImageFetcher(), clock, loggers.CreateLogger<LibraryWriter>());
        var now = clock.GetUtcNow().UtcDateTime;
        var seeds = demo ? Standard.Concat(DemoExtras) : Standard;

        foreach (var s in seeds)
        {
            var pressing = FixtureCatalog.ByKey(s.Key)!;
            var result = await writer.AddCopyAsync(FixtureCatalog.Details(pressing, LookupSource.Discogs), new CopyDraft
            {
                MediaCondition = s.Media,
                SleeveCondition = s.Sleeve,
                Shelf = s.Shelf,
                PricePaid = s.Paid,
                Store = s.Store,
                Rating = s.Rating,
                Source = CopySource.Manual,
                PurchaseDate = DateOnly.FromDateTime(now.AddDays(-400)),
            }, cancellationToken);

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var release = await db.Releases.FirstAsync(r => r.Id == result.ReleaseId, cancellationToken);
            release.IsSample = true;
            foreach (var (daysAgo, source) in s.Plays)
            {
                db.Plays.Add(new Play { ReleaseId = release.Id, CopyId = result.CopyId, PlayedAt = now.AddDays(-daysAgo).Date.AddHours(20), Source = source });
            }
            AddSamplePrices(db, release.Id, pressing, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (demo) await SeedDemoExtrasAsync(writer, now, cancellationToken);
    }

    private static void AddSamplePrices(LifeHubDbContext db, int releaseId, FixturePressing p, DateTime now)
    {
        var checkedAt = now.AddDays(-2).Date;
        db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = releaseId, Source = PriceSource, Low = Math.Round(p.BasePrice * 0.72m, 2), CheckedAt = checkedAt });
        foreach (var g in Enum.GetValues<MediaCondition>())
        {
            db.PriceSnapshots.Add(new PriceSnapshot
            {
                ReleaseId = releaseId, Source = PriceSource, Condition = g,
                Suggested = Math.Round(p.BasePrice * FakeDiscogsClient.ConditionFactor(g), 2), CheckedAt = checkedAt,
            });
        }
    }

    private async Task SeedDemoExtrasAsync(LibraryWriter writer, DateTime now, CancellationToken ct)
    {
        // Wishlist: two of these are in the demo Discogs collection, so importing shows wishlist → owned.
        foreach (var (key, priority) in new[] { ("kettle-second", WishlistPriority.High), ("chambres-lp", WishlistPriority.Medium), ("rustbelt-lp", WishlistPriority.Low) })
        {
            var p = FixtureCatalog.ByKey(key)!;
            await writer.AddToWishlistAsync(FixtureCatalog.Details(p, LookupSource.Discogs), priority, ct);
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        foreach (var r in await db.Releases.Where(r => !r.IsSample).ToListAsync(ct))
        {
            r.IsSample = true;
            AddSamplePrices(db, r.Id, FixtureCatalog.ByDiscogsId(r.DiscogsReleaseId!.Value)!, now);
        }

        // A game and a book, so every library tab has something.
        var studio = new Artist { Name = "Brightmoss Studio", SortName = "Brightmoss Studio" };
        var game = new Release
        {
            Title = "Starfall Tactics", MediaType = MediaType.Game, Format = ReleaseFormat.Cartridge, Platform = "Switch",
            Year = 2023, LabelName = "Brightmoss", IsSample = true, CreatedAt = now, GroupId = "sample:starfall",
        };
        game.Artists.Add(new ReleaseArtist { Release = game, Artist = studio, Role = ArtistRole.Developer });
        game.Genres.Add(new ReleaseGenre { Release = game, Genre = await GenreAsync(db, "Strategy", ct) });
        game.Copies.Add(new Copy { Release = game, AddedAt = now.AddDays(-20), Shelf = "Games", Rating = 4, MediaCondition = MediaCondition.NearMint, SleeveCondition = SleeveCondition.NearMint, Source = CopySource.Manual });
        // Sessions logged by hand: a Switch has no sync (decision 042). Steam's Starfall Tactics isn't credited here.
        foreach (var (daysAgo, minutes) in new[] { (2, 90), (6, 45), (9, 120), (16, 60) })
        {
            game.Plays.Add(new Play { Release = game, PlayedAt = now.AddDays(-daysAgo).AddHours(-3), Source = PlaySource.Manual, Minutes = minutes });
        }
        db.Releases.Add(game);

        var author = new Artist { Name = "Elena Marsh", SortName = "Marsh, Elena" };
        var book = new Release
        {
            Title = "The Cartographer's Daughter", MediaType = MediaType.Book, Format = ReleaseFormat.Hardcover,
            Year = 2021, LabelName = "Harrow & Finch", IsSample = true, CreatedAt = now, GroupId = "sample:cartographer",
        };
        book.Artists.Add(new ReleaseArtist { Release = book, Artist = author, Role = ArtistRole.Author });
        book.Genres.Add(new ReleaseGenre { Release = book, Genre = await GenreAsync(db, "Fiction", ct) });
        book.Copies.Add(new Copy { Release = book, AddedAt = now.AddDays(-60), Shelf = "Books", Rating = 5, Source = CopySource.Manual });
        db.Releases.Add(book);

        db.MatchQueue.Add(new MatchQueueEntry { Kind = MatchKind.Barcode, Value = "5012345678900", CreatedAt = now.AddDays(-1), Note = "Sample: a barcode nothing knows yet" });
        await db.SaveChangesAsync(ct);

        foreach (var (title, svgKey) in new[] { (game, "starfall"), (book, "cartographer") })
        {
            var svg = FixtureImageFetcher.Svg(title.Title, title.ArtistDisplay, svgKey == "starfall" ? "#12304A" : "#3A2412", svgKey == "starfall" ? "#75A9FF" : "#F2B45C", title.Id * 37,
                width: 600, height: svgKey == "starfall" ? 840 : 900);
            title.CoverPath = await storage.SaveCoverAsync(title.Id, new StoredImage(System.Text.Encoding.UTF8.GetBytes(svg), "image/svg+xml"), null, ct);
        }

        // Loans (decision 049): one past its back-by day, one not due yet, one already back.
        var today = DateOnly.FromDateTime(now);
        var vinyl = await db.Copies.Where(c => c.Release!.IsSample && c.Release.Format == ReleaseFormat.Vinyl).OrderBy(c => c.Id).Take(3).ToListAsync(ct);
        if (vinyl.Count == 3)
        {
            db.CopyLoans.Add(new CopyLoan { CopyId = vinyl[0].Id, Borrower = "Sam Ortega", LentOn = today.AddDays(-45), DueBack = today.AddDays(-15), CreatedAt = now.AddDays(-45) });
            db.CopyLoans.Add(new CopyLoan { CopyId = vinyl[1].Id, Borrower = "Priya", LentOn = today.AddDays(-6), DueBack = today.AddDays(24), Notes = "Took the inner sleeve too", CreatedAt = now.AddDays(-6) });
            db.CopyLoans.Add(new CopyLoan { CopyId = vinyl[2].Id, Borrower = "Grandma Rose", LentOn = today.AddDays(-80), DueBack = today.AddDays(-50), ReturnedOn = today.AddDays(-52), CreatedAt = now.AddDays(-80) });
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task<Genre> GenreAsync(LifeHubDbContext db, string name, CancellationToken ct) =>
        await db.Genres.FirstOrDefaultAsync(g => g.Name == name, ct) ?? new Genre { Name = name };

    /// <summary>Deletes every sample release (and its copies, plays, prices and covers). Real records are untouched.</summary>
    public async Task<int> RemoveAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var samples = await db.Releases.Where(r => r.IsSample).ToListAsync(cancellationToken);
        foreach (var r in samples) await storage.DeleteAsync(r.CoverPath, cancellationToken);
        db.Releases.RemoveRange(samples);
        await db.SaveChangesAsync(cancellationToken);

        // Tidy artists and genres nothing refers to any more.
        db.Artists.RemoveRange(await db.Artists.Where(a => !a.Releases.Any()).ToListAsync(cancellationToken));
        db.Genres.RemoveRange(await db.Genres.Where(g => !g.Releases.Any()).ToListAsync(cancellationToken));
        db.MatchQueue.RemoveRange(await db.MatchQueue.Where(m => m.Note != null && m.Note.StartsWith("Sample:")).ToListAsync(cancellationToken));
        if (!await db.AppSettings.AnyAsync(s => s.Key == SettingKeys.SampleDataRemoved, cancellationToken))
        {
            db.AppSettings.Add(new AppSetting { Key = SettingKeys.SampleDataRemoved, Value = clock.GetUtcNow().ToString("O") });
        }
        await db.SaveChangesAsync(cancellationToken);
        return samples.Count;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Releases.CountAsync(r => r.IsSample, cancellationToken);
    }
}
