using LifeHub.Core.Insights;

namespace LifeHub.Tests.Core.Insights;

public sealed class HobbyRoundupTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    private const string Rss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:dc="http://purl.org/dc/elements/1.1/">
          <channel>
            <title>Reviews</title>
            <item>
              <title>Bon Iver: &lt;i&gt;SABLE, fABLE&lt;/i&gt;</title>
              <link>https://example.com/bon-iver</link>
              <pubDate>Sun, 20 Dec 2026 15:04:05 GMT</pubDate>
              <description>&lt;p&gt;A warm &amp;amp; quiet record.&lt;/p&gt;</description>
            </item>
            <item>
              <title>Not a link</title>
              <link>javascript:alert(1)</link>
            </item>
            <item>
              <title>Plain http</title>
              <link>http://example.com/insecure</link>
            </item>
            <item>
              <title>Eastern time</title>
              <link>https://example.com/est</link>
              <pubDate>Mon, 21 Dec 2026 07:00:00 EST</pubDate>
            </item>
          </channel>
        </rss>
        """;

    private const string Atom = """
        <?xml version="1.0" encoding="utf-8"?>
        <feed xmlns="http://www.w3.org/2005/Atom">
          <title>Bricks</title>
          <entry>
            <title>New Zelda set</title>
            <link rel="alternate" href="https://example.com/zelda"/>
            <link rel="enclosure" href="https://example.com/zelda.jpg"/>
            <published>2026-12-19T10:00:00Z</published>
            <summary type="html">A &lt;b&gt;big&lt;/b&gt; one.</summary>
          </entry>
        </feed>
        """;

    [Fact]
    public void Reads_rss_with_plain_text_and_safe_links_only()
    {
        var entries = HobbyRoundup.Parse(Rss);
        Assert.Equal(["https://example.com/bon-iver", "https://example.com/est"], entries.Select(e => e.Url));
        var first = entries[0];
        Assert.Equal(("Bon Iver: SABLE, fABLE", "A warm & quiet record."), (first.Title, first.Summary));
        Assert.Equal(new DateTime(2026, 12, 20, 15, 4, 5, DateTimeKind.Utc), first.PublishedUtc);
        Assert.Equal(new DateTime(2026, 12, 21, 12, 0, 0), entries[1].PublishedUtc);
    }

    [Fact]
    public void Reads_atom()
    {
        var e = Assert.Single(HobbyRoundup.Parse(Atom));
        Assert.Equal(("New Zelda set", "https://example.com/zelda", "A big one."), (e.Title, e.Url, e.Summary));
        Assert.Equal(new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc), e.PublishedUtc);
    }

    [Fact]
    public void Refuses_doctypes_and_rubbish()
    {
        const string evil = """<?xml version="1.0"?><!DOCTYPE r [<!ENTITY x SYSTEM "file:///etc/passwd">]><rss><channel><item><title>&x;</title><link>https://e.com/a</link></item></channel></rss>""";
        Assert.DoesNotContain(HobbyRoundup.Parse(evil), e => e.Title.Contains("root", StringComparison.Ordinal));
        Assert.Empty(HobbyRoundup.Parse("not xml"));
        Assert.Empty(HobbyRoundup.Parse(""));
    }

    [Fact]
    public void Long_summaries_are_clipped_at_a_word()
    {
        var words = string.Join(' ', Enumerable.Repeat("vinyl", 100));
        var xml = $"<rss><channel><item><title>T</title><link>https://e.com/a</link><description>{words}</description></item></channel></rss>";
        var s = Assert.Single(HobbyRoundup.Parse(xml)).Summary!;
        Assert.True(s.Length <= HobbyRoundup.MaxSummary + 1);
        Assert.EndsWith("vinyl…", s);
    }

    [Fact]
    public void Feed_lists_keep_only_named_https_feeds()
    {
        var feeds = HobbyRoundup.ParseFeeds("""
            Music | https://pitchfork.com/feed/feed-news/rss
            no bar here
            LEGO|http://brickset.com/feed
            | https://nohobby.com/feed
            Music | https://PITCHFORK.com/feed/feed-news/rss
            Cavs | https://cavsnation.com/feed
            """);
        Assert.Equal([new RoundupFeed("Music", "https://pitchfork.com/feed/feed-news/rss"), new RoundupFeed("Cavs", "https://cavsnation.com/feed")], feeds);
        Assert.Equal(feeds, HobbyRoundup.ParseFeeds(HobbyRoundup.FormatFeeds(feeds)));
        Assert.All(HobbyRoundup.DefaultFeeds, f => Assert.True(HobbyRoundup.IsWebAddress(f.Url)));
    }

    [Fact]
    public void Matches_whole_names_only_and_skips_generic_ones()
    {
        Interest[] interests = [new("Wings", "on your shelf"), new("The National", "on your shelf"), new("Various Artists", "on your shelf"), new("Bon Iver", "on your wishlist")];
        FeedEntry E(string title) => new(title, "https://e.com/" + title.GetHashCode(), Now, null);

        Assert.Null(HobbyRoundup.MatchOf(E("Wingspan expansion announced"), interests));
        Assert.Equal("Wings", HobbyRoundup.MatchOf(E("Paul McCartney and Wings reissue"), interests)?.Name);
        Assert.Equal("The National", HobbyRoundup.MatchOf(E("the national announce a tour"), interests)?.Name);
        Assert.Null(HobbyRoundup.MatchOf(E("Various Artists compilation"), interests));
        Assert.Equal("on your wishlist", HobbyRoundup.MatchOf(E("Bon Iver live"), interests)?.Why);
    }

    [Fact]
    public void Picks_matches_first_then_newest_up_to_four_per_hobby()
    {
        Interest[] interests = [new("Mac Miller", "on your shelf")];
        var entries = Enumerable.Range(1, 6)
            .Select(i => ("Music", new FeedEntry($"Story {i}", $"https://e.com/{i}", Now.AddHours(-i), null)))
            .Append(("Music", new FeedEntry("Mac Miller archive", "https://e.com/mac", Now.AddDays(-5), null)))
            .Append(("Music", new FeedEntry("Too old", "https://e.com/old", Now.AddDays(-20), null)))
            .Append(("Cavs", new FeedEntry("Cavs win", "https://e.com/cavs", Now.AddHours(-30), null)))
            .ToList();

        var picks = HobbyRoundup.Pick(entries, interests, Now);

        Assert.Equal(["Mac Miller archive", "Story 1", "Story 2", "Story 3", "Cavs win"], picks.Select(p => p.Entry.Title));
        Assert.Equal("Mac Miller", picks[0].Match?.Name);
        Assert.All(picks.Skip(1), p => Assert.Null(p.Match));
    }
}
