using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Streaming;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Streaming;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.MediaVault;

/// <summary>Spotify and Steam sync against the offline fakes (decision 041).</summary>
public sealed class StreamingSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 10, 23, 30, 0)); // a Thursday, after the evening's listening
    private readonly LibraryWriter _writer;
    private readonly PlatformSettings _settings;
    private readonly SpotifyAccount _account;
    private ISpotifyClient _spotify;

    public StreamingSyncTests()
    {
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions { StoragePath = Path.GetTempPath() }), _clock);
        _spotify = new FakeSpotifyClient(_clock);
        _account = new SpotifyAccount(_spotify, _settings, new EphemeralDataProtectionProvider(), _clock);
    }

    public void Dispose() => _db.Dispose();

    private StreamingSync Sync(ISpotifyClient? spotify = null, SpotifyAccount? account = null) => new(
        _db, spotify ?? _spotify, new FakeSteamClient(_clock), account ?? _account, new LibraryQueries(_db),
        new LibraryEditor(_db, new InMemoryStorage(), _clock), _settings, _clock, NullLogger<StreamingSync>.Instance);

    private Task ConnectAsync(SpotifyAccount? account = null) =>
        (account ?? _account).ConnectAsync(FakeSpotifyClient.FakeCode, new Uri("https://lifehub.example/settings/spotify/callback"));

    [Fact]
    public async Task Nothing_syncs_until_spotify_is_connected()
    {
        Assert.Null(await Sync().SyncSpotifyAsync());
    }

    [Fact]
    public async Task A_sync_stores_tracks_stats_and_logs_album_plays_for_the_shelf_only()
    {
        await _writer.AddCopyAsync(Build.Details("Blue Hours", "Ada Brightwater Quartet", sourceId: "1", groupId: "g1"), new CopyDraft());
        // MusicBrainz source: Build.Details gives every Discogs artist the same id, which would merge the two artists.
        await _writer.AddCopyAsync(Build.Details("Salt & Static", "Mira Okafor", LookupSource.MusicBrainz, sourceId: "6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f02", groupId: "g2"), new CopyDraft());
        await ConnectAsync();

        var result = await Sync().SyncSpotifyAsync();

        Assert.NotNull(result);
        Assert.Empty(result.Problems);
        Assert.Equal(50, result.NewTracks);           // Spotify remembers only the last 50
        Assert.Equal(15 + 21, result.TopItems);       // 5 artists and 7 tracks, three spans each
        Assert.Equal(4, result.SavedAlbums);
        await using var db = _db.CreateDbContext();
        var plays = await db.Plays.Include(p => p.Release).ToListAsync();
        Assert.NotEmpty(plays);
        Assert.All(plays, p => Assert.Equal(PlaySource.Spotify, p.Source));
        Assert.All(plays, p => Assert.Null(p.CopyId));
        Assert.Contains(plays, p => p.Release!.Title == "Salt & Static"); // matched despite "(Deluxe Edition)"
        Assert.DoesNotContain(plays, p => p.Release!.Title == "Kettle Pond"); // not on the shelf
    }

    [Fact]
    public async Task Syncing_again_adds_nothing_twice()
    {
        await _writer.AddCopyAsync(Build.Details("Blue Hours", "Ada Brightwater Quartet", sourceId: "1", groupId: "g1"), new CopyDraft());
        await ConnectAsync();
        await Sync().SyncSpotifyAsync();
        await using var before = _db.CreateDbContext();
        var plays = await before.Plays.CountAsync();

        var again = await Sync().SyncSpotifyAsync();

        Assert.Equal(0, again!.NewTracks);
        Assert.Equal(0, again.AlbumPlays);
        await using var db = _db.CreateDbContext();
        Assert.Equal(plays, await db.Plays.CountAsync());
        Assert.Equal(36, await db.SpotifyTopItems.CountAsync()); // replaced, not appended
    }

    [Fact]
    public async Task An_endpoint_spotify_refuses_is_reported_and_the_rest_still_syncs()
    {
        var refusing = new RefusingTopSpotify(new FakeSpotifyClient(_clock));
        var account = new SpotifyAccount(refusing, _settings, new EphemeralDataProtectionProvider(), _clock);
        await ConnectAsync(account);

        var result = await Sync(refusing, account).SyncSpotifyAsync();

        Assert.True(result!.NewTracks > 0);
        Assert.Equal(4, result.SavedAlbums);
        var problem = Assert.Single(result.Problems);
        Assert.Contains("403", problem);
        Assert.Equal(problem, await _settings.GetAsync(LifeHub.Core.Platform.SettingKeys.SpotifyStatus));
    }

    [Fact]
    public async Task The_refresh_token_is_stored_encrypted_and_disconnecting_forgets_it()
    {
        await ConnectAsync();

        var stored = await _settings.GetAsync(LifeHub.Core.Platform.SettingKeys.SpotifyRefreshToken);
        Assert.NotNull(stored);
        Assert.DoesNotContain("sample-refresh", stored);
        Assert.Equal("Sample listener", await _settings.GetAsync(LifeHub.Core.Platform.SettingKeys.SpotifyAccountName));

        await _account.DisconnectAsync();
        Assert.False(await _account.IsConnectedAsync());
        Assert.Null(await _account.AccessTokenAsync());
    }

    [Fact]
    public void A_connect_state_is_accepted_once_signed_and_refused_when_forged()
    {
        var state = _account.CreateState();

        Assert.True(_account.IsValidState(state));
        Assert.False(_account.IsValidState(state + "x"));
        Assert.False(_account.IsValidState("connect:1234"));
        Assert.False(_account.IsValidState(null));
    }

    [Fact]
    public async Task Steam_starts_from_a_baseline_then_logs_a_play_for_a_pc_game_on_the_shelf()
    {
        await using (var db = _db.CreateDbContext())
        {
            var game = Build.Release("Lighthouse Keeper", "Tidewater Games");
            game.MediaType = MediaType.Game;
            game.Platform = "PC";
            game.Copies.Add(new Copy { AddedAt = _clock.Now });
            db.Releases.Add(game);
            await db.SaveChangesAsync();
        }

        var first = await Sync().SyncSteamAsync();
        Assert.Equal(0, first!.GamePlays);       // the first reading is only a baseline
        Assert.Null(first.Problem);

        _clock.Now = _clock.Now.AddDays(1).Date.AddHours(23);   // Friday evening: 35 minutes of Lighthouse Keeper
        var second = await Sync().SyncSteamAsync();

        Assert.Equal(1, second!.GamePlays);
        await using var check = _db.CreateDbContext();
        var play = await check.Plays.SingleAsync();
        Assert.Equal(PlaySource.Steam, play.Source);

        Assert.Equal(35, play.Minutes);               // the play carries that day's Steam time

        var third = await Sync().SyncSteamAsync();   // same day again: no second play
        Assert.Equal(0, third!.GamePlays);
    }

    [Fact]
    public async Task Sessions_logged_by_hand_are_counted_apart_from_steam()
    {
        int releaseId;
        await using (var db = _db.CreateDbContext())
        {
            var game = Build.Release("Starfall Tactics", "Brightmoss Studio");
            game.MediaType = MediaType.Game;
            game.Platform = "Switch";
            game.Copies.Add(new Copy { AddedAt = _clock.Now });
            db.Releases.Add(game);
            await db.SaveChangesAsync();
            releaseId = game.Id;
        }
        var editor = new LibraryEditor(_db, new InMemoryStorage(), _clock);
        await editor.LogPlayAsync(releaseId, null, PlaySource.Manual, _clock.Now.AddDays(-2), minutes: 90);
        await editor.LogPlayAsync(releaseId, null, PlaySource.Shortcut, _clock.Now.AddDays(-5), minutes: 30);
        await editor.LogPlayAsync(releaseId, null, PlaySource.Manual, _clock.Now.AddDays(-3));            // no time given
        await editor.LogPlayAsync(releaseId, null, PlaySource.Manual, _clock.Now.AddDays(-40), minutes: 60); // too long ago

        await Sync().SyncSteamAsync();   // Steam's Starfall Tactics is a PC game: not this Switch copy
        var stats = await new StreamingQueries(_db, _spotify, new FakeSteamClient(_clock), _settings, new LibraryQueries(_db), _clock).SteamAsync();

        var row = Assert.Single(stats.HandLogged);
        Assert.Equal(120, row.Minutes);
        Assert.Equal(2, row.Sessions);
        Assert.Equal("Switch", row.Platform);
    }

    [Fact]
    public async Task The_demo_seed_fills_past_steam_days_once()
    {
        await Sync().SeedSteamHistoryAsync(FakeSteamClient.TotalsAt, 14);
        var stats = await new StreamingQueries(_db, _spotify, new FakeSteamClient(_clock), _settings, new LibraryQueries(_db), _clock).SteamAsync();

        Assert.Contains(stats.Games, g => g.Name == "Starfall Tactics" && g.Minutes > 0);
        Assert.True(stats.MinutesLast30Days > 0);

        await using var db = _db.CreateDbContext();
        var rows = await db.GamePlaytimes.CountAsync();
        await Sync().SeedSteamHistoryAsync(FakeSteamClient.TotalsAt, 14);   // already seeded: nothing more
        Assert.Equal(rows, await db.GamePlaytimes.CountAsync());
    }

    private sealed class RefusingTopSpotify(ISpotifyClient inner) : ISpotifyClient
    {
        public bool IsConfigured => true;
        public Uri AuthorizeUrl(string state, Uri redirectUri) => inner.AuthorizeUrl(state, redirectUri);
        public Task<SpotifyTokens> ExchangeCodeAsync(string code, Uri redirectUri, CancellationToken cancellationToken) => inner.ExchangeCodeAsync(code, redirectUri, cancellationToken);
        public Task<SpotifyTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) => inner.RefreshAsync(refreshToken, cancellationToken);
        public Task<string?> DisplayNameAsync(string accessToken, CancellationToken cancellationToken) => inner.DisplayNameAsync(accessToken, cancellationToken);
        public Task<IReadOnlyList<SpotifyPlayedTrack>> RecentlyPlayedAsync(string accessToken, DateTime? afterUtc, CancellationToken cancellationToken) => inner.RecentlyPlayedAsync(accessToken, afterUtc, cancellationToken);
        public Task<IReadOnlyList<SpotifyTopEntry>> TopAsync(string accessToken, SpotifyTopKind kind, SpotifyTimeRange range, CancellationToken cancellationToken) =>
            throw new SpotifyApiException(System.Net.HttpStatusCode.Forbidden, "Spotify answered 403.");
        public Task<IReadOnlyList<SpotifySavedAlbumEntry>> SavedAlbumsAsync(string accessToken, int max, CancellationToken cancellationToken) => inner.SavedAlbumsAsync(accessToken, max, cancellationToken);
    }
}
