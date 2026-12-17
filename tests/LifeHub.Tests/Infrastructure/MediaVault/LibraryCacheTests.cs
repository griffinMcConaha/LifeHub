using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

/// <summary>
/// The shared library snapshot: loaded once, shared by everyone, and dropped the moment the
/// library changes, however the change is written.
/// </summary>
public sealed class LibraryCacheTests : IDisposable
{
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 16, 12, 0, 0));
    private readonly LibraryCache _cache;
    private readonly TestDb _db;
    private readonly LibraryQueries _queries;
    private readonly LibraryWriter _writer;
    private readonly LibraryEditor _editor;

    public LibraryCacheTests()
    {
        _cache = new LibraryCache(_clock);
        _db = new TestDb(new LibraryCacheInterceptor(_cache));
        _queries = new LibraryQueries(_db, _cache);
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _editor = new LibraryEditor(_db, new InMemoryStorage(), _clock);
    }

    public void Dispose() => _db.Dispose();

    private Task<AddResult> AddAsync(string title, string id, MediaCondition? grade = MediaCondition.NearMint) =>
        _writer.AddCopyAsync(Build.Details(title, sourceId: id, groupId: $"discogs-master:{id}"), new CopyDraft { MediaCondition = grade });

    [Fact]
    public async Task The_snapshot_is_loaded_once_and_shared()
    {
        await AddAsync("Salt & Static", "1");
        var first = await _queries.LoadAsync();
        var second = await _queries.LoadAsync();

        Assert.Same(first, second);
        Assert.Equal(1, _cache.Loads);
    }

    [Fact]
    public async Task Callers_arriving_together_share_one_load()
    {
        await AddAsync("Salt & Static", "1");
        var loads = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _queries.LoadAsync()));

        Assert.All(loads, s => Assert.Same(loads[0], s));
        Assert.Equal(1, _cache.Loads);
    }

    [Fact]
    public async Task Adding_a_record_shows_up_on_the_next_read()
    {
        await AddAsync("Salt & Static", "1");
        Assert.Single((await _queries.LoadAsync()).Tiles);

        await AddAsync("Night Bus Home", "2");

        Assert.Equal(2, (await _queries.LoadAsync()).Tiles.Count);
    }

    [Fact]
    public async Task Logging_and_deleting_a_play_both_refresh_the_snapshot()
    {
        var added = await AddAsync("Salt & Static", "1");
        Assert.Equal(0, (await _queries.LoadAsync()).Tiles[0].Plays.Count);

        var play = await _editor.LogPlayAsync(added.ReleaseId, added.CopyId, PlaySource.Manual);
        Assert.Equal(1, (await _queries.LoadAsync()).Tiles[0].Plays.Count);

        // ExecuteDelete skips SaveChanges; the interceptor still sees it.
        await _editor.DeletePlayAsync(play);
        Assert.Equal(0, (await _queries.LoadAsync()).Tiles[0].Plays.Count);
    }

    [Fact]
    public async Task A_bulk_update_refreshes_the_snapshot()
    {
        var added = await AddAsync("Salt & Static", "1");
        Assert.Null((await _queries.LoadAsync()).Copies.Single().Shelf);

        await using (var db = _db.CreateDbContext())
        {
            await db.Copies.Where(c => c.Id == added.CopyId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Shelf, "A1"));
        }

        Assert.Equal("A1", (await _queries.LoadAsync()).Copies.Single().Shelf);
    }

    [Fact]
    public async Task A_snapshot_loaded_before_a_transaction_commits_is_not_kept()
    {
        var added = await AddAsync("Salt & Static", "1");
        await using (var db = _db.CreateDbContext())
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Plays.Add(new Play { ReleaseId = added.ReleaseId, PlayedAt = _clock.Now, Source = PlaySource.Manual });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        Assert.Equal(1, (await _queries.LoadAsync()).Tiles[0].Plays.Count);
        Assert.True(_cache.Version >= 2, "the write and the commit each move the version on");
    }

    [Fact]
    public async Task Writes_outside_the_library_keep_the_snapshot()
    {
        await AddAsync("Salt & Static", "1");
        var before = await _queries.LoadAsync();

        await new ApiTokens(_db, _clock).CreateAsync("Phone");

        Assert.Same(before, await _queries.LoadAsync());
    }

    [Fact]
    public async Task An_old_snapshot_is_reloaded_after_ten_minutes()
    {
        await AddAsync("Salt & Static", "1");
        var before = await _queries.LoadAsync();

        _clock.Now = _clock.Now.AddMinutes(11);

        Assert.NotSame(before, await _queries.LoadAsync());
        Assert.Equal(2, _cache.Loads);
    }

    [Fact]
    public async Task One_caller_giving_up_does_not_cancel_the_shared_load()
    {
        await AddAsync("Salt & Static", "1");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _queries.LoadAsync(cancelled.Token));

        Assert.Single((await _queries.LoadAsync()).Tiles);
        Assert.Equal(1, _cache.Loads);
    }

    [Fact]
    public async Task Without_a_cache_every_read_is_fresh()
    {
        await AddAsync("Salt & Static", "1");
        var plain = new LibraryQueries(_db);

        Assert.NotSame(await plain.LoadAsync(), await plain.LoadAsync());
    }

    [Fact]
    public async Task Only_the_newest_prices_are_loaded_and_values_match_the_full_history()
    {
        var graded = await AddAsync("Salt & Static", "1", MediaCondition.NearMint);
        var ungraded = await AddAsync("Night Bus Home", "2", grade: null);
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await using (var db = _db.CreateDbContext())
        {
            for (var day = 0; day < 30; day++)
            {
                foreach (var release in new[] { graded.ReleaseId, ungraded.ReleaseId })
                {
                    db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = release, Source = "Discogs", Low = 10 + day, CheckedAt = t0.AddDays(day) });
                    db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = release, Source = "Discogs", Condition = MediaCondition.NearMint, Suggested = 30 + day, CheckedAt = t0.AddDays(day) });
                    db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = release, Source = "Discogs", Condition = MediaCondition.VeryGood, Suggested = 20 + day, CheckedAt = t0.AddDays(day) });
                }
            }
            // The very newest check found no listing at all: the figure before it still counts.
            db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = graded.ReleaseId, Source = "Discogs", CheckedAt = t0.AddDays(40) });
            await db.SaveChangesAsync();
        }

        var snapshot = await _queries.LoadAsync();
        Assert.All(snapshot.Releases, r => Assert.InRange(r.PriceSnapshots.Count, 1, 3));

        var full = (await _queries.LoadGroupAsync($"release:{graded.ReleaseId}"))
            .Concat(await _queries.LoadGroupAsync($"release:{ungraded.ReleaseId}"))
            .SelectMany(r => r.Copies).ToList();
        Assert.Equal(91, full.Single(c => c.Id == graded.CopyId).Release!.PriceSnapshots.Count);

        var light = CollectionValuation.Estimate(snapshot.Copies);
        var heavy = CollectionValuation.Estimate(full);
        Assert.Equal((heavy.Low, heavy.High, heavy.Currency, heavy.NewestCheck), (light.Low, light.High, light.Currency, light.NewestCheck));
        Assert.Equal((39m, 59m), (light.Low, light.High));
        Assert.Equal(heavy.Ungraded, light.Ungraded);
        Assert.Equal(39m, light.Ungraded.Total);
    }

    [Theory]
    [InlineData("INSERT INTO \"mv_plays\" (\"ReleaseId\") VALUES (@p0) RETURNING \"Id\";", true)]
    [InlineData("UPDATE \"mv_copies\" AS m SET \"Shelf\" = @p WHERE m.\"Id\" = @id", true)]
    [InlineData("DELETE FROM \"mv_plays\" AS m WHERE m.\"Id\" = @id", true)]
    [InlineData("UPDATE \"app_settings\" SET \"Value\" = @p0 WHERE \"Key\" = @p1;", true)]
    [InlineData("SELECT m.\"Id\", m.\"UpdatedAt\" FROM \"mv_releases\" AS m", false)]
    [InlineData("UPDATE \"api_tokens\" SET \"LastUsedAt\" = @p0 WHERE \"Id\" = @p1;", false)]
    [InlineData("INSERT INTO \"lo_tasks\" (\"Title\") VALUES (@p0);", false)]
    [InlineData("", false)]
    public void Only_writes_to_library_tables_count(string sql, bool expected) =>
        Assert.Equal(expected, LibraryCacheInterceptor.IsLibraryWrite(sql));
}
