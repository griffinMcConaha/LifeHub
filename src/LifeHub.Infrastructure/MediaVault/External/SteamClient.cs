using System.Globalization;
using System.Text.Json;
using LifeHub.Core.MediaVault.Streaming;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>"Steam" section. The Web API key is a server-side secret; the SteamID64 is not.</summary>
public sealed class SteamOptions
{
    public const string SectionName = "Steam";
    public string? ApiKey { get; set; }
    /// <summary>The 17-digit SteamID64 (steamcommunity.com/profiles/…).</summary>
    public string? SteamId { get; set; }
}

/// <summary>Steam Web API: IPlayerService/GetOwnedGames, read-only.</summary>
public sealed class SteamClient(HttpClient http, IOptions<SteamOptions> options) : ISteamClient
{
    public const string BaseUrl = "https://api.steampowered.com/";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(options.Value.ApiKey)
        && options.Value.SteamId is { } id && id.Trim().Length == 17 && id.Trim().All(char.IsAsciiDigit);

    public async Task<IReadOnlyList<SteamOwnedGame>> OwnedGamesAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured) return [];
        var url = $"IPlayerService/GetOwnedGames/v1/?key={Uri.EscapeDataString(options.Value.ApiKey!.Trim())}&steamid={options.Value.SteamId!.Trim()}"
            + "&include_appinfo=1&include_played_free_games=1&format=json";
        using var response = await http.GetAsync(url, cancellationToken);
        // The key is in the query string, so never echo the URL into an error.
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Steam answered {(int)response.StatusCode}.", null, response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return Parse(doc.RootElement);
    }

    internal static IReadOnlyList<SteamOwnedGame> Parse(JsonElement root)
    {
        // A private profile answers {"response":{}}: no games, not an error.
        if (!root.TryGetProperty("response", out var response) || !response.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array) return [];
        var list = new List<SteamOwnedGame>();
        foreach (var g in games.EnumerateArray())
        {
            if (!g.TryGetProperty("appid", out var idEl) || !idEl.TryGetInt32(out var appId)) continue;
            var name = g.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : "App " + appId.ToString(CultureInfo.InvariantCulture);
            var minutes = g.TryGetProperty("playtime_forever", out var p) && p.TryGetInt32(out var m) ? m : 0;
            DateTime? last = g.TryGetProperty("rtime_last_played", out var r) && r.TryGetInt64(out var secs) && secs > 0
                ? DateTimeOffset.FromUnixTimeSeconds(secs).UtcDateTime
                : null;
            list.Add(new SteamOwnedGame(appId, name, minutes, last));
        }
        return list;
    }
}
