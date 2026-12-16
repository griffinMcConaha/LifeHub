using LifeHub.Core.MediaVault;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

/// <summary>NFC stickers are often read twice, so a tag play counts once per few minutes (decision 040).</summary>
public sealed class PlayLoggingTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 10, 20, 0, 0));
    private readonly LibraryWriter _writer;
    private readonly LibraryEditor _editor;

    public PlayLoggingTests()
    {
        _writer = new LibraryWriter(_db, _storage, new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _editor = new LibraryEditor(_db, _storage, _clock);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_second_tap_within_five_minutes_returns_the_same_play()
    {
        var releaseId = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;

        var first = await _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag);
        _clock.Now = _clock.Now.AddMinutes(4);
        var second = await _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag);

        Assert.False(first.AlreadyLogged);
        Assert.True(second.AlreadyLogged);
        Assert.Equal(first.PlayId, second.PlayId);
        await using var db = _db.CreateDbContext();
        var play = await db.Plays.SingleAsync();
        Assert.Equal(PlaySource.NfcTag, play.Source);
    }

    [Fact]
    public async Task Five_reads_of_a_sticker_at_once_log_one_play()
    {
        var releaseId = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;

        var taps = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag))));

        Assert.Single(taps, t => !t.AlreadyLogged);
        Assert.Single(taps.Select(t => t.PlayId).Distinct());
        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Plays.CountAsync());
    }

    [Fact]
    public async Task A_tap_after_the_window_is_a_new_play()
    {
        var releaseId = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;

        await _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag);
        _clock.Now = _clock.Now.Add(LibraryEditor.RepeatWindow).AddSeconds(1);
        var later = await _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag);

        Assert.False(later.AlreadyLogged);
        Assert.Equal(_clock.Now, await _editor.LastPlayedAsync(releaseId));
        await using var db = _db.CreateDbContext();
        Assert.Equal(2, await db.Plays.CountAsync());
    }

    [Fact]
    public async Task A_manual_play_just_before_counts_as_the_same_listen()
    {
        var releaseId = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;

        await _editor.LogPlayAsync(releaseId, null, PlaySource.Manual);
        var tap = await _editor.LogPlayOnceAsync(releaseId, null, PlaySource.NfcTag);

        Assert.True(tap.AlreadyLogged);
    }

    [Fact]
    public async Task Another_record_is_not_held_back()
    {
        var a = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;
        var b = (await _writer.AddCopyAsync(Build.Details("Night Ferry", sourceId: "2"), new CopyDraft())).ReleaseId;

        await _editor.LogPlayOnceAsync(a, null, PlaySource.NfcTag);
        var other = await _editor.LogPlayOnceAsync(b, null, PlaySource.NfcTag);

        Assert.False(other.AlreadyLogged);
        Assert.Null(await _editor.LastPlayedAsync(999));
    }

    [Fact]
    public async Task A_session_keeps_its_length_and_an_impossible_one_is_refused()
    {
        var releaseId = (await _writer.AddCopyAsync(Build.Details("Salt & Static", sourceId: "1"), new CopyDraft())).ReleaseId;

        var id = await _editor.LogPlayAsync(releaseId, null, PlaySource.Manual, minutes: 90);

        await using var db = _db.CreateDbContext();
        Assert.Equal(90, (await db.Plays.SingleAsync(p => p.Id == id)).Minutes);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _editor.LogPlayAsync(releaseId, null, PlaySource.Manual, minutes: 0));
    }
}
