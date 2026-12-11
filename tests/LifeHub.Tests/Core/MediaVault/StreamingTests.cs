using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

/// <summary>Spotify and Steam rules from decision 041.</summary>
public sealed class StreamingTests
{
    private static readonly DateTime T0 = new(2026, 12, 10, 19, 0, 0, DateTimeKind.Utc);

    private static StreamedTrack Track(string id, int minutesIn, string album = "Blue Hours", string artist = "Ada Brightwater Quartet", int? total = 8, string? albumId = "alb1") => new()
    {
        SpotifyTrackId = id, TrackName = "Track " + id, AlbumName = album, ArtistName = artist,
        SpotifyAlbumId = albumId, AlbumTrackCount = total, DurationMs = 240_000, PlayedAt = T0.AddMinutes(minutesIn),
    };

    private static LibraryTile Owned(string title, string artist, MediaType type = MediaType.Music, string? platform = null)
    {
        var r = Build.Release(title, artist);
        r.MediaType = type;
        r.Platform = platform;
        r.Copies.Add(Build.Copy());
        return LibraryTiles.Build([r]).Single();
    }

    [Theory]
    [InlineData("Blue Hours (Deluxe Edition)", "Blue Hours")]
    [InlineData("Abbey Road - Remastered 2019", "Abbey Road")]
    [InlineData("Rumours [Super Deluxe]", "Rumours")]
    [InlineData("(What's the Story) Morning Glory?", "(What's the Story) Morning Glory?")]
    [InlineData("Hollow Knight™", "Hollow Knight")]
    [InlineData("Live - Remastered", "Live")]
    public void Edition_notes_are_dropped_and_real_titles_kept(string streaming, string expected) =>
        Assert.Equal(expected, StreamingMatch.CleanTitle(streaming));

    [Fact]
    public void An_album_matches_the_shelf_despite_edition_notes_and_a_leading_The()
    {
        var tiles = new[] { Owned("Night Ferry", "The Lantern Choir"), Owned("Blue Hours", "Ada Brightwater Quartet") };

        Assert.Equal("Night Ferry", StreamingMatch.FindAlbum(tiles, "Night Ferry (2026 Remaster)", "Lantern Choir")?.Primary.Title);
        Assert.Null(StreamingMatch.FindAlbum(tiles, "Night Ferry", "Somebody Else"));
        Assert.Null(StreamingMatch.FindGame(tiles, "Night Ferry"));
    }

    [Fact]
    public void A_steam_game_matches_a_pc_game_on_the_shelf_only()
    {
        var tiles = new[] { Owned("Hollow Knight", "Team Cherry", MediaType.Game, "PC"), Owned("Hollow", "Someone"), Owned("Starfall Tactics", "Brightmoss", MediaType.Game, "Switch") };

        Assert.Equal("Hollow Knight", StreamingMatch.FindGame(tiles, "Hollow Knight™")?.Primary.Title);
        Assert.Null(StreamingMatch.FindGame(tiles, "Hollow"));               // music, not a game
        Assert.Null(StreamingMatch.FindGame(tiles, "Starfall Tactics"));     // the Switch copy isn't the Steam one
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData(1, null)]
    [InlineData(3, 2)]
    [InlineData(8, 4)]
    [InlineData(20, 5)]
    public void Half_the_album_between_two_and_five_tracks_makes_a_listen(int? total, int? needed) =>
        Assert.Equal(needed, AlbumListens.TracksNeeded(total));

    [Fact]
    public void Tracks_of_one_album_close_together_are_one_sitting()
    {
        var tracks = new[] { Track("a", 0), Track("b", 4), Track("c", 8), Track("d", 12), Track("x", 14, "Other", "Someone", 10, "alb2") };

        var sittings = AlbumListens.Sittings(tracks);

        var blue = sittings.Single(s => s.AlbumName == "Blue Hours");
        Assert.Equal(4, blue.DistinctTracks);
        Assert.True(blue.IsListen);
        Assert.Equal(T0.AddMinutes(-4), blue.StartedAt);
        Assert.False(sittings.Single(s => s.AlbumName == "Other").IsListen);
    }

    [Fact]
    public void A_long_gap_splits_sittings_and_repeats_of_one_track_count_once()
    {
        var tracks = new[] { Track("a", 0), Track("a", 4), Track("a", 8), Track("b", 12), Track("c", 60), Track("d", 64) };

        var sittings = AlbumListens.Sittings(tracks);

        Assert.Equal(2, sittings.Count);
        Assert.All(sittings, s => Assert.False(s.IsListen)); // 2 different tracks each, 4 needed
    }

    [Fact]
    public void A_sitting_is_judged_only_once_it_has_settled()
    {
        var sitting = AlbumListens.Sittings([Track("a", 0)]).Single();

        Assert.False(AlbumListens.IsSettled(sitting, T0.AddMinutes(20)));
        Assert.True(AlbumListens.IsSettled(sitting, T0.AddMinutes(31)));
    }

    [Fact]
    public void Steam_totals_become_minutes_per_day_from_the_second_reading()
    {
        var day = new DateOnly(2026, 12, 8);
        var rows = new[]
        {
            new GamePlaytime { SteamAppId = 1, Name = "Hollow Knight", Date = day, TotalMinutes = 600 },
            new GamePlaytime { SteamAppId = 1, Name = "Hollow Knight", Date = day.AddDays(1), TotalMinutes = 690 },
            new GamePlaytime { SteamAppId = 1, Name = "Hollow Knight", Date = day.AddDays(2), TotalMinutes = 700 },
        };

        var days = GamePlaytimeDays.Days(rows);

        Assert.Equal([90, 10], days.Select(d => d.Minutes));
        Assert.Equal(day.AddDays(1), days[0].Date);
    }

    [Fact]
    public void A_sync_adds_baselines_updates_today_and_skips_unchanged_games()
    {
        var today = new DateOnly(2026, 12, 10);
        var latest = new Dictionary<int, GamePlaytime>
        {
            [1] = new() { Id = 11, SteamAppId = 1, Name = "A", Date = today, TotalMinutes = 100 },
            [2] = new() { Id = 12, SteamAppId = 2, Name = "B", Date = today.AddDays(-3), TotalMinutes = 50 },
            [3] = new() { Id = 13, SteamAppId = 3, Name = "C", Date = today.AddDays(-1), TotalMinutes = 70 },
        };

        var writes = GamePlaytimeDays.Plan(latest, [(1, "A", 130), (2, "B", 80), (3, "C", 70), (4, "D", 0), (5, "E", 25)], today);

        Assert.Equal(11, writes.Single(w => w.SteamAppId == 1).UpdateRowId);   // played more today
        Assert.Null(writes.Single(w => w.SteamAppId == 2).UpdateRowId);        // a new day's row
        Assert.DoesNotContain(writes, w => w.SteamAppId is 3 or 4);            // unchanged; never played
        Assert.Equal(25, writes.Single(w => w.SteamAppId == 5).TotalMinutes);  // first reading: baseline
    }

    [Fact]
    public void Buy_next_wants_more_than_one_mention_and_skips_the_shelf_and_wishlist()
    {
        var listens = AlbumListens.Sittings([
            Track("a", 0, "Salt & Static", "Mira Okafor", 6, "s"), Track("b", 4, "Salt & Static", "Mira Okafor", 6, "s"), Track("c", 8, "Salt & Static", "Mira Okafor", 6, "s"),
            Track("a", 0, "Blue Hours", "Ada Brightwater Quartet", 6, "b"), Track("b", 4, "Blue Hours", "Ada Brightwater Quartet", 6, "b"), Track("c", 8, "Blue Hours", "Ada Brightwater Quartet", 6, "b"),
        ]);
        var saved = new[]
        {
            new SpotifySavedAlbum { SpotifyAlbumId = "1", Name = "Lone Save", ArtistName = "Nobody" },
            new SpotifySavedAlbum { SpotifyAlbumId = "2", Name = "Harbour Lights (Deluxe)", ArtistName = "The Lantern Choir" },
        };
        var top = new[]
        {
            new SpotifyTopItem { Kind = SpotifyTopKind.Track, SpotifyId = "t1", Name = "Tide", ArtistName = "The Lantern Choir", AlbumName = "Harbour Lights" },
        };
        var shelf = new[] { Build.Release("Blue Hours", "Ada Brightwater Quartet") };

        var hints = StreamingHints.BuyNext(listens, saved, top, shelf);

        // Both score 3 (one listen; saved plus a top track), so the tie goes by title.
        Assert.Equal(["Harbour Lights (Deluxe)", "Salt & Static"], hints.Select(h => h.Album));
        Assert.Equal(["saved on Spotify", "a top track"], hints[0].Reasons);
        Assert.Equal("Harbour Lights The Lantern Choir", hints[0].Query);
    }

    [Fact]
    public void A_wishlist_album_shows_any_spotify_sign_even_a_single_one()
    {
        var saved = new[] { new SpotifySavedAlbum { SpotifyAlbumId = "1", Name = "Second Kettle - 2024 Remaster", ArtistName = "Juniper Vale" } };
        var wished = Build.Release("Second Kettle", "Juniper Vale");
        wished.Id = 7;
        var other = Build.Release("Chambres", "Odile Renard");
        other.Id = 8;

        var signs = StreamingHints.ForWishlist([], saved, [], [wished, other]);

        var sign = Assert.Single(signs);
        Assert.Equal(7, sign.Key);                       // matched despite "- 2024 Remaster"
        Assert.Equal(["saved on Spotify"], sign.Value.Reasons);
    }
}
