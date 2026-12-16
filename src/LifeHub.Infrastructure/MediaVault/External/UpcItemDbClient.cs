using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// Video games by barcode or title, from UPCitemdb's free lookup (api.upcitemdb.com/prod/trial),
/// which needs no key and allows about 100 requests a day from one address. It knows retail
/// products in general, so only items that read as a game for a known platform are kept; a
/// console, controller or anything else is dropped. Records, books and films have their own sources.
/// </summary>
public sealed partial class UpcItemDbClient(HttpClient http, IMemoryCache cache) : IMetadataSource
{
    public const string BaseUrl = "https://api.upcitemdb.com/prod/trial/";

    public LookupSource Source => LookupSource.UpcItemDb;
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        string url;
        if (query.Kind == LookupKind.Barcode)
        {
            // A book's barcode is its ISBN: Open Library has it, so don't spend a daily lookup.
            if (Isbn.Normalize(query.Value) is not null) return [];
            url = "lookup?upc=" + Uri.EscapeDataString(query.Value);
        }
        else if (query.Kind == LookupKind.Text && LooksLikeGameSearch(query.Value))
        {
            url = "search?s=" + Uri.EscapeDataString(query.Value.Trim()) + "&match_mode=0&type=product";
        }
        else
        {
            // Plain text is shared by every source; only spend the small daily allowance on a
            // search that names a platform ("zelda switch", "elden ring ps5").
            return [];
        }

        var found = await cache.GetOrCreateAsync("upc:" + url, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
            using var response = await http.GetAsync(url, cancellationToken);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return (IReadOnlyList<ReleaseCandidate>)[];
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new HttpRequestException("UPCitemdb's free daily lookups are used up; try again tomorrow, or type the title.", null, response.StatusCode);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return Parse(doc.RootElement);
        }) ?? [];
        // Keep the found items so details can be built without a second request.
        foreach (var c in found) cache.Set("upc:item:" + c.SourceId, c, TimeSpan.FromHours(24));
        return found;
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue<ReleaseCandidate>("upc:item:" + sourceId, out var c) || c is null)
        {
            // Not in the cache (server restarted between search and pick): look the barcode up again.
            var again = await SearchAsync(new LookupQuery(LookupKind.Barcode, sourceId), cancellationToken);
            c = again.FirstOrDefault(x => x.SourceId == sourceId);
            if (c is null) return null;
        }
        return ToDetails(c);
    }

    internal static ReleaseDetails ToDetails(ReleaseCandidate c) => new()
    {
        Summary = c,
        Artists = c.ArtistDisplay is { Length: > 0 } publisher && publisher != UnknownPublisher ? [new ArtistCredit(publisher, null, null, null)] : [],
        Identifiers = c.Barcode is { } b ? [new IdentifierInfo(IdentifierType.Barcode, b, "UPC")] : [],
        CoverLargeUrl = c.ThumbnailUrl,
        CoverThumbnailUrl = c.ThumbnailUrl,
    };

    private const string UnknownPublisher = "Unknown publisher";

    /// <summary>Items that read as a game for a known platform, as candidates. Everything else is dropped.</summary>
    internal static IReadOnlyList<ReleaseCandidate> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        var list = new List<ReleaseCandidate>();
        foreach (var item in items.EnumerateArray())
        {
            var rawTitle = Str(item, "title");
            if (string.IsNullOrWhiteSpace(rawTitle)) continue;
            var category = Str(item, "category") ?? "";
            var platform = PlatformOf(rawTitle + " " + Str(item, "model") + " " + category);
            if (platform is null || !IsGame(rawTitle, category)) continue;
            var barcode = Str(item, "upc") ?? Str(item, "ean");
            if (barcode is null) continue;
            Uri? image = null;
            if (item.TryGetProperty("images", out var imgs) && imgs.ValueKind == JsonValueKind.Array)
            {
                foreach (var i in imgs.EnumerateArray())
                {
                    if (Uri.TryCreate(i.GetString(), UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps) { image = u; break; }
                }
            }
            var physical = platform.Cartridge ? ReleaseFormat.Cartridge : ReleaseFormat.Disc;
            list.Add(new ReleaseCandidate
            {
                Source = LookupSource.UpcItemDb,
                SourceId = barcode,
                Title = CleanTitle(rawTitle),
                ArtistDisplay = Str(item, "brand") is { Length: > 0 } brand ? brand : UnknownPublisher,
                Barcode = barcode,
                MediaType = MediaType.Game,
                Format = physical,
                Platform = platform.Name,
                FormatDisplay = $"{platform.Name} game",
                ThumbnailUrl = image,
                // Every copy of one game on one platform shares a tile, whatever its barcode.
                GroupId = "game:" + CleanTitle(rawTitle).ToLowerInvariant() + "|" + platform.Name.ToLowerInvariant(),
            });
        }
        // The same game is often listed twice (UPC and EAN of one box).
        return [.. list.GroupBy(c => c.Title + "|" + c.Platform, StringComparer.OrdinalIgnoreCase).Select(g => g.First())];
    }

    internal sealed record PlatformInfo(string Name, bool Cartridge);

    /// <summary>Most specific first: "PlayStation 5" before "PlayStation", "Switch 2" before "Switch".</summary>
    private static readonly (Regex Pattern, PlatformInfo Platform)[] Platforms =
    [
        (P(@"\bnintendo switch 2\b|\bswitch 2\b"), new("Switch 2", true)),
        (P(@"\bnintendo switch\b|\bswitch\b"), new("Switch", true)),
        (P(@"\bplaystation\s*5\b|\bps5\b"), new("PS5", false)),
        (P(@"\bplaystation\s*4\b|\bps4\b"), new("PS4", false)),
        (P(@"\bplaystation\s*3\b|\bps3\b"), new("PS3", false)),
        (P(@"\bplaystation\s*2\b|\bps2\b"), new("PS2", false)),
        (P(@"\bplaystation vita\b|\bps vita\b"), new("PS Vita", true)),
        (P(@"\bxbox series x\b|\bxbox series s\b|\bxbox series\b"), new("Xbox Series X|S", false)),
        (P(@"\bxbox one\b"), new("Xbox One", false)),
        (P(@"\bxbox 360\b"), new("Xbox 360", false)),
        (P(@"\bnintendo 3ds\b|\b3ds\b"), new("3DS", true)),
        (P(@"\bnintendo ds\b"), new("DS", true)),
        (P(@"\bwii u\b"), new("Wii U", false)),
        (P(@"\bwii\b"), new("Wii", false)),
        (P(@"\bgamecube\b"), new("GameCube", false)),
    ];

    internal static PlatformInfo? PlatformOf(string text) =>
        Platforms.FirstOrDefault(p => p.Pattern.IsMatch(text)).Platform;

    /// <summary>A game, not the console, a controller, a gift card or a case.</summary>
    internal static bool IsGame(string title, string category)
    {
        if (NotAGame().IsMatch(title)) return false;
        if (category.Contains("Console", StringComparison.OrdinalIgnoreCase) || category.Contains("Accessor", StringComparison.OrdinalIgnoreCase)) return false;
        return category.Length == 0
            || category.Contains("Video Game", StringComparison.OrdinalIgnoreCase)
            || category.Contains("Software", StringComparison.OrdinalIgnoreCase)
            || category.Contains("Media", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Marvel's Spider-Man 2 - PlayStation 5" → "Marvel's Spider-Man 2"; keeps the title alone.</summary>
    internal static string CleanTitle(string raw)
    {
        var t = PlatformTail().Replace(raw.Trim(), "");
        t = Bracketed().Replace(t, m => PlatformOf(m.Value) is not null ? "" : m.Value);
        t = t.Trim().TrimEnd('-', '–', ',', ':').Trim();
        return t.Length > 0 ? t : raw.Trim();
    }

    /// <summary>Only searches that name a platform go to the daily allowance.</summary>
    internal static bool LooksLikeGameSearch(string text) => PlatformOf(text) is not null;

    private static Regex P(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex(@"\b(console|controller|gift card|headset|charging|charger|memory card|joy-con|dualsense|dualshock|amiibo|skin|carrying case|case for|bundle with console)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotAGame();

    [GeneratedRegex(@"\s*[-–,:|]\s*(for\s+)?(nintendo switch( 2)?|switch( 2)?|playstation\s*\d|ps\d|xbox (series [xs](\|s)?|one|360)|wii u|wii|nintendo 3?ds|3ds|gamecube)(\s+(edition|game))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PlatformTail();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Bracketed();
}
