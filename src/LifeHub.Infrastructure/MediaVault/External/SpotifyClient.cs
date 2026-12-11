using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Streaming;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>"Spotify" section: the owner's own Spotify app. The secret is server-side only.</summary>
public sealed class SpotifyOptions
{
    public const string SectionName = "Spotify";
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>Optional override; otherwise {Reminders:PublicUrl}/settings/spotify/callback. Must match the Spotify app exactly.</summary>
    public string? RedirectUri { get; set; }
}

/// <summary>Spotify refused a call. <see cref="Forbidden"/>: this app may not use that endpoint (decision 041).</summary>
public sealed class SpotifyApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public bool Forbidden => Status == HttpStatusCode.Forbidden;
    public bool Unauthorized => Status is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest;
}

/// <summary>Spotify Web API and accounts service. Read-only scopes; nothing is ever changed on Spotify.</summary>
public sealed class SpotifyClient(HttpClient api, HttpClient accounts, IOptions<SpotifyOptions> options, TimeProvider clock) : ISpotifyClient
{
    public const string ApiBase = "https://api.spotify.com/v1/";
    public const string AccountsBase = "https://accounts.spotify.com/";
    public const string Scopes = "user-read-recently-played user-top-read user-library-read user-read-private";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ClientId) && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    public Uri AuthorizeUrl(string state, Uri redirectUri)
    {
        ArgumentNullException.ThrowIfNull(redirectUri);
        var q = $"client_id={Uri.EscapeDataString(options.Value.ClientId!.Trim())}&response_type=code&redirect_uri={Uri.EscapeDataString(redirectUri.ToString())}"
            + $"&scope={Uri.EscapeDataString(Scopes)}&state={Uri.EscapeDataString(state)}";
        return new Uri(AccountsBase + "authorize?" + q);
    }

    public Task<SpotifyTokens> ExchangeCodeAsync(string code, Uri redirectUri, CancellationToken cancellationToken) =>
        TokenAsync(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri.ToString() }, null, cancellationToken);

    public Task<SpotifyTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        TokenAsync(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken }, refreshToken, cancellationToken);

    public async Task<string?> DisplayNameAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var doc = await GetAsync(accessToken, "me", cancellationToken);
        var root = doc.RootElement;
        return Str(root, "display_name") ?? Str(root, "id");
    }

    public async Task<IReadOnlyList<SpotifyPlayedTrack>> RecentlyPlayedAsync(string accessToken, DateTime? afterUtc, CancellationToken cancellationToken)
    {
        var url = "me/player/recently-played?limit=50";
        if (afterUtc is { } after) url += "&after=" + new DateTimeOffset(DateTime.SpecifyKind(after, DateTimeKind.Utc)).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        using var doc = await GetAsync(accessToken, url, cancellationToken);
        var list = new List<SpotifyPlayedTrack>();
        foreach (var item in Items(doc.RootElement))
        {
            if (!item.TryGetProperty("track", out var track) || track.ValueKind != JsonValueKind.Object) continue;
            if (Str(track, "id") is not { } id || Str(item, "played_at") is not { } at) continue; // local files have no id
            var album = track.TryGetProperty("album", out var a) ? a : default;
            list.Add(new SpotifyPlayedTrack(
                DateTime.Parse(at, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                id, Str(track, "name") ?? "", Int(track, "duration_ms") ?? 0,
                album.ValueKind == JsonValueKind.Object ? Str(album, "id") : null,
                album.ValueKind == JsonValueKind.Object ? Str(album, "name") ?? "" : "",
                album.ValueKind == JsonValueKind.Object ? Int(album, "total_tracks") : null,
                FirstArtist(album.ValueKind == JsonValueKind.Object ? album : track) ?? FirstArtist(track) ?? ""));
        }
        return list;
    }

    public async Task<IReadOnlyList<SpotifyTopEntry>> TopAsync(string accessToken, SpotifyTopKind kind, SpotifyTimeRange range, CancellationToken cancellationToken)
    {
        var type = kind == SpotifyTopKind.Artist ? "artists" : "tracks";
        using var doc = await GetAsync(accessToken, $"me/top/{type}?limit=50&time_range={RangeName(range)}", cancellationToken);
        var list = new List<SpotifyTopEntry>();
        var rank = 0;
        foreach (var item in Items(doc.RootElement))
        {
            if (Str(item, "id") is not { } id) continue;
            rank++;
            if (kind == SpotifyTopKind.Artist)
            {
                var genres = item.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array
                    ? g.EnumerateArray().Select(x => x.GetString()).OfType<string>().ToList()
                    : [];
                list.Add(new SpotifyTopEntry(rank, id, Str(item, "name") ?? "", null, null, genres));
            }
            else
            {
                var album = item.TryGetProperty("album", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
                list.Add(new SpotifyTopEntry(rank, id, Str(item, "name") ?? "",
                    (album.ValueKind == JsonValueKind.Object ? FirstArtist(album) : null) ?? FirstArtist(item),
                    album.ValueKind == JsonValueKind.Object ? Str(album, "name") : null, []));
            }
        }
        return list;
    }

    public async Task<IReadOnlyList<SpotifySavedAlbumEntry>> SavedAlbumsAsync(string accessToken, int max, CancellationToken cancellationToken)
    {
        var list = new List<SpotifySavedAlbumEntry>();
        for (var offset = 0; offset < max; offset += 50)
        {
            using var doc = await GetAsync(accessToken, $"me/albums?limit=50&offset={offset}", cancellationToken);
            var page = 0;
            foreach (var item in Items(doc.RootElement))
            {
                page++;
                if (!item.TryGetProperty("album", out var album) || Str(album, "id") is not { } id) continue;
                var year = Str(album, "release_date") is { Length: >= 4 } d && int.TryParse(d[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : (int?)null;
                var added = Str(item, "added_at") is { } s ? DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal) : clock.GetUtcNow().UtcDateTime;
                list.Add(new SpotifySavedAlbumEntry(id, Str(album, "name") ?? "", FirstArtist(album) ?? "", year, Int(album, "total_tracks") ?? 0, added));
            }
            var next = doc.RootElement.TryGetProperty("next", out var n) && n.ValueKind == JsonValueKind.String;
            if (page < 50 || !next) break;
        }
        return list.Take(max).ToList();
    }

    internal static string RangeName(SpotifyTimeRange range) => range switch
    {
        SpotifyTimeRange.ShortTerm => "short_term",
        SpotifyTimeRange.MediumTerm => "medium_term",
        _ => "long_term",
    };

    private async Task<SpotifyTokens> TokenAsync(Dictionary<string, string> form, string? previousRefresh, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AccountsBase + "api/token") { Content = new FormUrlEncodedContent(form) };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Value.ClientId?.Trim()}:{options.Value.ClientSecret?.Trim()}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        using var response = await accounts.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Never include the body: it can echo the code. The status says enough.
            throw new SpotifyApiException(response.StatusCode, $"Spotify refused the sign-in ({(int)response.StatusCode}).");
        }
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = doc.RootElement;
        var access = Str(root, "access_token") ?? throw new SpotifyApiException(HttpStatusCode.BadGateway, "Spotify sent no access token.");
        var expiresIn = Int(root, "expires_in") ?? 3600;
        // A refresh may not send a new refresh token; the old one then stays valid.
        return new SpotifyTokens(access, Str(root, "refresh_token") ?? previousRefresh, clock.GetUtcNow().UtcDateTime.AddSeconds(expiresIn - 60));
    }

    private async Task<JsonDocument> GetAsync(string accessToken, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiBase + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await api.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent) return JsonDocument.Parse("{}");
        if (!response.IsSuccessStatusCode) throw new SpotifyApiException(response.StatusCode, $"Spotify answered {(int)response.StatusCode} for {path.Split('?')[0]}.");
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
    }

    private static IEnumerable<JsonElement> Items(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray()
            : [];

    private static string? FirstArtist(JsonElement e) =>
        e.TryGetProperty("artists", out var artists) && artists.ValueKind == JsonValueKind.Array
            ? artists.EnumerateArray().Select(a => Str(a, "name")).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}
