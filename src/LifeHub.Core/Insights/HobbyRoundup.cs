using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace LifeHub.Core.Insights;

/// <summary>A news feed for one of your hobbies.</summary>
public sealed record RoundupFeed(string Hobby, string Url);

/// <summary>One story read from a feed: title, link, when, and a short plain-text summary.</summary>
public sealed record FeedEntry(string Title, string Url, DateTime? PublishedUtc, string? Summary);

/// <summary>Something LifeHub knows you're into, such as an artist on your shelf, and where that comes from.</summary>
public sealed record Interest(string Name, string Why);

/// <summary>A story picked for the roundup, with what in your collections it matches, if anything.</summary>
public sealed record RoundupPick(string Hobby, FeedEntry Entry, Interest? Match);

/// <summary>
/// The hobby roundup (decision 086): stories from a few feeds about your hobbies, with the ones that
/// mention something in your collections first. Read on your own server; nothing about you is sent anywhere.
/// </summary>
public static partial class HobbyRoundup
{
    /// <summary>Feeds to start with, one or two per hobby. Edit the list on the Roundup page.</summary>
    public static IReadOnlyList<RoundupFeed> DefaultFeeds { get; } =
    [
        new("Music", "https://pitchfork.com/feed/feed-album-reviews/rss"),
        new("Music", "https://pitchfork.com/feed/feed-news/rss"),
        new("LEGO", "https://brickset.com/feed"),
        new("Nintendo", "https://www.nintendolife.com/feeds/news"),
        new("PC games", "https://www.pcgamer.com/rss/"),
        new("Cavs", "https://cavsnation.com/feed"),
        new("Books", "https://bookriot.com/feed/"),
    ];

    public const int MaxFeeds = 20;
    public const int PerHobby = 4;
    public const int MaxPicks = 20;
    public const int KeepDays = 21;
    public const int MaxSummary = 300;
    public const int MaxTitle = 300;

    // ---------- Feeds you keep ----------

    /// <summary>"Hobby | https://…", one per line. Lines that aren't a hobby and an https address are skipped.</summary>
    public static IReadOnlyList<RoundupFeed> ParseFeeds(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var list = new List<RoundupFeed>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var bar = line.IndexOf('|', StringComparison.Ordinal);
            if (bar <= 0) continue;
            var hobby = line[..bar].Trim();
            var url = line[(bar + 1)..].Trim();
            if (hobby.Length is 0 or > 40 || !IsWebAddress(url) || url.Length > 500) continue;
            if (list.Any(f => string.Equals(f.Url, url, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(new(hobby, url));
            if (list.Count == MaxFeeds) break;
        }
        return list;
    }

    public static string FormatFeeds(IEnumerable<RoundupFeed> feeds) => string.Join('\n', feeds.Select(f => $"{f.Hobby} | {f.Url}"));

    /// <summary>Only https links are followed or shown.</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(u.Host);

    // ---------- Reading a feed ----------

    /// <summary>Reads RSS 2.0 or Atom. No DTDs, no external entities; anything unreadable gives no entries.</summary>
    public static IReadOnlyList<FeedEntry> Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return [];
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersFromEntities = 1024 };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException) { return []; }

        var root = doc.Root;
        if (root is null) return [];
        var list = new List<FeedEntry>();
        XNamespace atom = "http://www.w3.org/2005/Atom";
        if (root.Name.LocalName == "feed")
        {
            foreach (var e in root.Elements(atom + "entry"))
            {
                var link = e.Elements(atom + "link").FirstOrDefault(l => (string?)l.Attribute("rel") is null or "alternate")?.Attribute("href")?.Value;
                Add(list, (string?)e.Element(atom + "title"), link,
                    (string?)e.Element(atom + "published") ?? (string?)e.Element(atom + "updated"),
                    (string?)e.Element(atom + "summary") ?? (string?)e.Element(atom + "content"));
            }
        }
        else
        {
            foreach (var item in root.Descendants().Where(x => x.Name.LocalName == "item"))
            {
                string? Child(string name) => item.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value;
                Add(list, Child("title"), Child("link"), Child("pubDate") ?? Child("date"), Child("description"));
            }
        }
        return list;
    }

    private static void Add(List<FeedEntry> list, string? title, string? link, string? date, string? summary)
    {
        var t = Clip(PlainText(title), MaxTitle);
        var url = link?.Trim();
        if (string.IsNullOrEmpty(t) || !IsWebAddress(url)) return;
        if (list.Any(x => x.Url == url)) return;
        var s = Clip(PlainText(summary), MaxSummary);
        list.Add(new FeedEntry(t, url!, ParseDate(date), string.IsNullOrEmpty(s) ? null : s));
    }

    private static DateTime? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        if (DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)) return d.UtcDateTime;
        // RFC 822 with a zone name, as most RSS writes it: "Mon, 21 Dec 2026 15:04:05 GMT" or "EST".
        var m = Rfc822().Match(t);
        if (m.Success && DateTime.TryParseExact(m.Groups["d"].Value, ["d MMM yyyy HH:mm:ss", "d MMM yyyy HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var u))
        {
            var offset = m.Groups["z"].Value switch { "EST" => -5, "EDT" => -4, "CST" => -6, "CDT" => -5, "MST" => -7, "MDT" => -6, "PST" => -8, "PDT" => -7, _ => 0 };
            return u.AddHours(-offset);
        }
        return null;
    }

    [GeneratedRegex(@"^(?:\w{3},\s*)?(?<d>\d{1,2} \w{3} \d{4} \d{2}:\d{2}(?::\d{2})?)\s*(?<z>[A-Z]{2,4})?$")]
    private static partial Regex Rfc822();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Tags dropped, entities decoded, whitespace squeezed.</summary>
    public static string PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = WebUtility.HtmlDecode(Tags().Replace(html, " "));
        return Spaces().Replace(text, " ").Trim();
    }

    private static string Clip(string s, int max)
    {
        if (s.Length <= max) return s;
        var cut = s[..max];
        var space = cut.LastIndexOf(' ');
        return (space > max / 2 ? cut[..space] : cut).TrimEnd('.', ',', ';', ':') + "…";
    }

    // ---------- Picking ----------

    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "Various", "Various Artists", "Unknown", "Unknown Artist", "Soundtrack", "Original Soundtrack", "Cast", "Orchestra",
    };

    /// <summary>
    /// Up to <see cref="PerHobby"/> stories per hobby from the last two weeks: stories that name something
    /// you own or want first, then the newest. A name counts only as a whole word or phrase, and short or
    /// generic names are ignored, so "Wings" doesn't match every story about wings.
    /// </summary>
    public static IReadOnlyList<RoundupPick> Pick(IEnumerable<(string Hobby, FeedEntry Entry)> entries, IReadOnlyList<Interest> interests, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(interests);
        var usable = interests.Where(Usable)
            .GroupBy(i => i.Name.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            // Longer names first, so "The National" wins over "National".
            .OrderByDescending(i => i.Name.Length).ToList();
        var since = nowUtc.AddDays(-14);

        var picks = entries
            .Where(e => (e.Entry.PublishedUtc ?? nowUtc) >= since)
            .GroupBy(e => e.Entry.Url, StringComparer.Ordinal).Select(g => g.First())
            .Select(e => new RoundupPick(e.Hobby, e.Entry, MatchOf(e.Entry, usable)))
            .ToList();

        return [.. picks.GroupBy(p => p.Hobby, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.OrderByDescending(p => p.Match is not null).ThenByDescending(p => p.Entry.PublishedUtc ?? DateTime.MinValue).Take(PerHobby))
            .OrderByDescending(p => p.Match is not null)
            .ThenByDescending(p => p.Entry.PublishedUtc ?? DateTime.MinValue)
            .Take(MaxPicks)];
    }

    private static bool Usable(Interest i) => i.Name.Trim().Length >= 4 && !Generic.Contains(i.Name.Trim());

    /// <summary>The first usable interest named in the story's title or summary, as a whole word.</summary>
    public static Interest? MatchOf(FeedEntry entry, IReadOnlyList<Interest> interests)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(interests);
        var text = entry.Title + " " + entry.Summary;
        foreach (var i in interests.Where(Usable))
        {
            var name = i.Name.Trim();
            var at = 0;
            while ((at = text.IndexOf(name, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                var end = at + name.Length;
                var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                if (before && after) return i;
                at = end;
            }
        }
        return null;
    }
}

/// <summary>A story kept from a feed, so the roundup loads instantly and dismissing one sticks.</summary>
public class RoundupItem
{
    public int Id { get; set; }
    public string Hobby { get; set; } = "";
    public string Feed { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime? PublishedAt { get; set; }
    public string? Summary { get; set; }
    public DateTime FetchedAt { get; set; }
    public bool Dismissed { get; set; }
}
