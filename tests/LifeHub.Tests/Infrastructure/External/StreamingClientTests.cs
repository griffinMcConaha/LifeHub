using System.Net;
using System.Text.Json;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>The real Spotify and Steam clients against hand-written responses (no account was available while building).</summary>
public sealed class StreamingClientTests
{
    private static readonly FixedClock Clock = new(new DateTime(2026, 12, 10, 21, 0, 0));
    private static readonly IOptions<SpotifyOptions> Configured = Options.Create(new SpotifyOptions { ClientId = "client", ClientSecret = "secret" });

    private static SpotifyClient Spotify(StubHttp api, StubHttp? accounts = null) =>
        new(api.Client(SpotifyClient.ApiBase), (accounts ?? new StubHttp()).Client(SpotifyClient.AccountsBase), Configured, Clock);

    [Fact]
    public async Task Recently_played_reads_tracks_with_their_album_and_skips_local_files()
    {
        var stub = new StubHttp().Json("me/player/recently-played", "spotify-recently-played.json");

        var tracks = await Spotify(stub).RecentlyPlayedAsync("token", null, default);

        Assert.Equal(2, tracks.Count);
        var first = tracks[0];
        Assert.Equal("trk2", first.TrackId);
        Assert.Equal("Salt & Static (Deluxe Edition)", first.AlbumName);
        Assert.Equal(12, first.AlbumTrackCount);
        Assert.Equal(new DateTime(2026, 12, 10, 20, 44, 4, 589, DateTimeKind.Utc), first.PlayedAtUtc);
        Assert.Equal("Mira Okafor", tracks[1].ArtistName); // the album's artist, not the featured guest
        Assert.Equal("Bearer token", stub.Requests[0].Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Top_artists_keep_rank_and_genres_and_ask_for_the_right_span()
    {
        var stub = new StubHttp().Json("me/top/artists", "spotify-top-artists.json");

        var top = await Spotify(stub).TopAsync("token", SpotifyTopKind.Artist, SpotifyTimeRange.ShortTerm, default);

        Assert.Equal(["Juniper Vale", "Low Orbit"], top.Select(t => t.Name));
        Assert.Equal(1, top[0].Rank);
        Assert.Equal(["folk", "pastoral folk"], top[0].Genres);
        Assert.Contains("time_range=short_term", stub.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saved_albums_read_year_and_saved_date()
    {
        var stub = new StubHttp().Json("me/albums", "spotify-saved-albums.json");

        var saved = await Spotify(stub).SavedAlbumsAsync("token", 500, default);

        Assert.Equal(2, saved.Count);
        Assert.Equal(1971, saved[0].Year);
        Assert.Equal(1973, saved[1].Year);
        Assert.Equal(new DateTime(2026, 11, 28, 9, 15, 0, DateTimeKind.Utc), saved[0].SavedAtUtc);
    }

    [Fact]
    public async Task A_forbidden_endpoint_raises_a_403_the_sync_can_report()
    {
        var stub = new StubHttp().Respond(_ => true, () => new HttpResponseMessage(HttpStatusCode.Forbidden));

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() => Spotify(stub).TopAsync("token", SpotifyTopKind.Track, SpotifyTimeRange.LongTerm, default));

        Assert.True(ex.Forbidden);
    }

    [Fact]
    public async Task The_code_exchange_uses_basic_auth_and_keeps_the_old_refresh_token_when_none_comes_back()
    {
        var accounts = new StubHttp().Respond(u => u.AbsolutePath == "/api/token",
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"new-access\",\"token_type\":\"Bearer\",\"expires_in\":3600}") });

        var tokens = await Spotify(new StubHttp(), accounts).RefreshAsync("old-refresh", default);

        Assert.Equal("new-access", tokens.AccessToken);
        Assert.Equal("old-refresh", tokens.RefreshToken);
        Assert.Equal("Basic", accounts.Requests[0].Headers.Authorization!.Scheme);
        Assert.Equal(Clock.Now.AddSeconds(3540), tokens.ExpiresAtUtc);
    }

    [Fact]
    public void The_authorize_link_asks_only_for_read_scopes_and_carries_the_state()
    {
        var url = Spotify(new StubHttp()).AuthorizeUrl("abc", new Uri("https://lifehub.example/settings/spotify/callback")).ToString();

        Assert.StartsWith("https://accounts.spotify.com/authorize?", url, StringComparison.Ordinal);
        Assert.Contains("state=abc", url, StringComparison.Ordinal);
        Assert.Contains("user-read-recently-played", Uri.UnescapeDataString(url), StringComparison.Ordinal);
        Assert.DoesNotContain("modify", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Steam_owned_games_parse_minutes_and_last_played()
    {
        var stub = new StubHttp().Json("GetOwnedGames", "steam-owned-games.json");
        var client = new SteamClient(stub.Client(SteamClient.BaseUrl), Options.Create(new SteamOptions { ApiKey = "key", SteamId = "76561198000000000" }));

        var games = await client.OwnedGamesAsync(default);

        Assert.Equal(412, games.Single(g => g.AppId == 900002).TotalMinutes);
        Assert.NotNull(games[0].LastPlayedUtc);
        Assert.Null(games[1].LastPlayedUtc);
    }

    [Theory]
    [InlineData("{\"response\":{}}")]
    [InlineData("{}")]
    public void A_private_steam_profile_is_no_games_not_an_error(string json) =>
        Assert.Empty(SteamClient.Parse(JsonDocument.Parse(json).RootElement));

    [Theory]
    [InlineData("key", "123")]
    [InlineData("", "76561198000000000")]
    public void Steam_needs_a_key_and_a_17_digit_id(string key, string id) =>
        Assert.False(new SteamClient(new HttpClient(), Options.Create(new SteamOptions { ApiKey = key, SteamId = id })).IsConfigured);
}
