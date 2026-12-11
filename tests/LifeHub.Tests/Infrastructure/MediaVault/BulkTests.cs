using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Bulk;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class BulkTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9));
    private readonly FakeDiscogsClient _discogs = new(TimeSpan.Zero);
    private readonly LibraryWriter _writer;

    public BulkTests() =>
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Discogs_import_adds_only_the_chosen_items_and_never_imports_one_twice()
    {
        var importer = new DiscogsImporter(_discogs, _writer, _db);
        var preview = await importer.PreviewAsync();
        Assert.Equal(10, preview.Count);
        Assert.All(preview, p => Assert.NotEqual(ImportItemState.AlreadyImported, p.State));

        var chosen = preview.Take(3).Select(p => p.Item).ToList();
        var summary = await importer.ImportAsync(chosen);
        Assert.Equal(3, summary.Added);

        await using (var db = _db.CreateDbContext())
        {
            Assert.Equal(3, await db.Copies.CountAsync());
            Assert.All(await db.Copies.ToListAsync(), c => Assert.Equal(CopySource.DiscogsImport, c.Source));
        }

        var again = await importer.PreviewAsync();
        Assert.Equal(3, again.Count(p => p.State == ImportItemState.AlreadyImported));
    }

    [Fact]
    public async Task Checking_many_results_at_once_matches_checking_each()
    {
        await _writer.AddCopyAsync(Build.Details("Harbour Lights", sourceId: "1001", groupId: "discogs-master:500"), new CopyDraft());
        await _writer.AddCopyAsync(Build.Details("Kettle Pond", sourceId: "2002", groupId: "discogs-master:600"), new CopyDraft());
        IncomingRelease[] incoming =
        [
            new(1001, null, "discogs-master:500"),   // the same pressing
            new(3003, null, "discogs-master:600"),   // another pressing of an owned album
            new(null, null, "tmdb:movie:101"),       // a film not in the library
            new(null, null, null),                   // nothing to match on
        ];

        var together = await _writer.CheckOwnershipAsync(incoming);
        var oneByOne = new List<OwnershipKind>();
        foreach (var i in incoming) oneByOne.Add((await _writer.CheckOwnershipAsync(i)).Kind);

        Assert.Equal([OwnershipKind.SameRelease, OwnershipKind.SameGroup, OwnershipKind.New, OwnershipKind.New], together.Select(o => o.Kind));
        Assert.Equal(oneByOne, together.Select(o => o.Kind));
        Assert.Empty(await _writer.CheckOwnershipAsync([]));
    }

    [Fact]
    public async Task Discogs_grades_carry_over_and_ungraded_items_need_grading()
    {
        var importer = new DiscogsImporter(_discogs, _writer, _db);
        var preview = await importer.PreviewAsync();
        await importer.ImportAsync(preview.Select(p => p.Item).ToList());

        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Copies.CountAsync(c => c.MediaCondition == null));
        Assert.True(await db.Copies.AnyAsync(c => c.MediaCondition == MediaCondition.Mint));
    }

    [Fact]
    public async Task Pasted_lines_resolve_against_the_library_then_the_search()
    {
        var details = (await _discogs.GetDetailsAsync((await _discogs.SearchAsync(LookupQuery.Guess("kettle pond"), default))[0].SourceId, default))!;
        await _writer.AddCopyAsync(details, new CopyDraft());
        var lookup = new LookupCoordinator([new FakeMusicBrainzClient(TimeSpan.Zero), _discogs], _writer, NullLogger<LookupCoordinator>.Instance);
        var importer = new ListImporter(lookup, new LibraryQueries(_db));

        var results = await importer.ResolveAsync("""
            Juniper Vale – Kettle Pond
            The Lantern Choir – Harbour Lights
            Mira Okafor - Salt & Static
            Nobody - Nothing At All
            just some words
            """);

        Assert.Equal(ListMatchKind.InLibrary, results[0].Kind);
        Assert.Equal(ListMatchKind.SeveralPressings, results[1].Kind);
        Assert.Contains(results[2].Kind, new[] { ListMatchKind.OneMatch, ListMatchKind.SeveralPressings });
        Assert.Equal(ListMatchKind.NoMatch, results[3].Kind);
        Assert.Equal(ListMatchKind.Unreadable, results[4].Kind);
        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Copies.CountAsync()); // resolving never adds anything
    }

    [Fact]
    public async Task Starting_a_shelf_session_ends_the_previous_one()
    {
        var sessions = new ShelfSessions(_db, _clock);
        var first = await sessions.StartAsync("Shelf 1", MediaCondition.VeryGoodPlus, null, false);
        var second = await sessions.StartAsync("Shelf 2", null, null, true);

        Assert.False((await sessions.GetAsync(first))!.IsActive);
        Assert.Equal(second, (await sessions.ActiveAsync())!.Id);
    }
}
