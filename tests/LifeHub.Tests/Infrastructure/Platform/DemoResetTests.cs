using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Seed;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Platform;

public sealed class DemoResetTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lifehub-demo-" + Guid.NewGuid().ToString("N"));
    private readonly SampleData _samples;

    public DemoResetTests() => _samples = new SampleData(_db, _storage, _clock, NullLoggerFactory.Instance);

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private DemoReset Reset(bool demo) =>
        new(_db, _samples, new LifeHub.Infrastructure.LifeOs.LifeOsSampleData(_db, _clock), CavsSample(), new LifeHub.Infrastructure.Closet.ClosetSampleData(_db, _clock), Options.Create(new LifeHubOptions { Demo = demo, StoragePath = _root }), NullLogger<DemoReset>.Instance);

    private LifeHub.Infrastructure.Cavs.CavsSampleData CavsSample()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        var cavs = new LifeHub.Infrastructure.Cavs.CavsService(_db, new LifeHub.Infrastructure.Cavs.FakeNbaSchedule(_clock), settings,
            new LifeHub.Infrastructure.Insights.ReminderService(_db, _clock), _clock, NullLogger<LifeHub.Infrastructure.Cavs.CavsService>.Instance);
        return new LifeHub.Infrastructure.Cavs.CavsSampleData(_db, cavs, _clock);
    }

    [Fact]
    public async Task Visitors_changes_are_wiped_and_the_samples_come_back()
    {
        await _samples.SeedAsync(demo: true);
        int expectedReleases, expectedPlays;
        await using (var db = _db.CreateDbContext())
        {
            expectedReleases = await db.Releases.CountAsync();
            expectedPlays = await db.Plays.CountAsync();
        }

        // A visitor adds a record, logs plays, makes a token, deletes a sample, uploads a photo.
        var writer = new LibraryWriter(_db, _storage, new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        await writer.AddCopyAsync(Build.Details("Visitor's Record", sourceId: "v1"), new CopyDraft());
        await new ApiTokens(_db, _clock).CreateAsync("Visitor");
        await using (var db = _db.CreateDbContext())
        {
            db.Plays.RemoveRange(db.Plays.Take(2));
            await db.SaveChangesAsync();
        }
        Directory.CreateDirectory(Path.Combine(_root, "photos"));
        await File.WriteAllTextAsync(Path.Combine(_root, "photos", "x.jpg"), "x");
        Directory.CreateDirectory(Path.Combine(_root, "keys"));
        await File.WriteAllTextAsync(Path.Combine(_root, "keys", "key.xml"), "k");

        await Reset(demo: true).ResetAsync();

        await using var after = _db.CreateDbContext();
        Assert.Equal(expectedReleases, await after.Releases.CountAsync());
        Assert.Equal(expectedPlays, await after.Plays.CountAsync());
        Assert.True(await after.CavsGames.AnyAsync(g => g.InPlan));
        Assert.Single(await after.CavsEvents.ToListAsync());
        Assert.True(await after.ClothingItems.AnyAsync());
        Assert.DoesNotContain(await after.Releases.Select(r => r.Title).ToListAsync(), t => t == "Visitor's Record");
        Assert.Empty(after.ApiTokens);
        Assert.False(Directory.Exists(Path.Combine(_root, "photos")));
        Assert.True(File.Exists(Path.Combine(_root, "keys", "key.xml")));
    }

    [Fact]
    public async Task It_refuses_to_run_outside_demo_mode()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reset(demo: false).ResetAsync());
    }

    [Theory]
    [InlineData("2026-12-09T01:00:00", "2026-12-09T03:00:00")]
    [InlineData("2026-12-09T03:00:00", "2026-12-10T03:00:00")]
    [InlineData("2026-12-09T22:15:00", "2026-12-10T03:00:00")]
    public void The_next_reset_is_the_coming_3am_utc(string now, string expected)
    {
        Assert.Equal(DateTime.Parse(expected), DemoReset.NextRunUtc(DateTime.Parse(now)));
    }
}
