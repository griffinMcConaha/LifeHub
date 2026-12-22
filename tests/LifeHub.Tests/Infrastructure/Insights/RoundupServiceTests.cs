using System.Net;
using System.Text;
using LifeHub.Core.Insights;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class RoundupServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc));
    private readonly Feeds _http = new();
    private readonly RoundupService _roundup;

    private sealed class Feeds : HttpMessageHandler, IHttpClientFactory
    {
        public Dictionary<string, (HttpStatusCode Status, string Body)> Pages { get; } = [];
        public List<string> Asked { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Asked.Add(url);
            if (!Pages.TryGetValue(url, out var page)) throw new HttpRequestException("unreachable");
            return Task.FromResult(new HttpResponseMessage(page.Status) { Content = new StringContent(page.Body, Encoding.UTF8, "application/rss+xml") });
        }
    }

    private static string Rss(params (string Title, string Url)[] items) =>
        "<rss><channel>" + string.Concat(items.Select(i => $"<item><title>{i.Title}</title><link>{i.Url}</link><pubDate>Sun, 20 Dec 2026 15:04:05 GMT</pubDate></item>")) + "</channel></rss>";

    public RoundupServiceTests()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        _roundup = new RoundupService(_db, settings, _http, _clock, NullLogger<RoundupService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Starts_with_the_default_feeds_until_you_save_your_own()
    {
        Assert.Equal(HobbyRoundup.DefaultFeeds, await _roundup.FeedsAsync());
        await _roundup.SaveFeedsAsync("Music | https://music.example/feed\nnonsense");
        Assert.Equal([new RoundupFeed("Music", "https://music.example/feed")], await _roundup.FeedsAsync());
        await _roundup.ResetFeedsAsync();
        Assert.Equal(HobbyRoundup.DefaultFeeds, await _roundup.FeedsAsync());
    }

    [Fact]
    public async Task Reads_feeds_keeps_each_story_once_and_says_which_feeds_failed()
    {
        await _roundup.SaveFeedsAsync("Music | https://music.example/feed\nLEGO | https://lego.example/feed\nCavs | https://cavs.example/feed");
        _http.Pages["https://music.example/feed"] = (HttpStatusCode.OK, Rss(("Big record", "https://music.example/a"), ("Small record", "https://music.example/b")));
        _http.Pages["https://lego.example/feed"] = (HttpStatusCode.NotFound, "");

        Assert.Equal(2, await _roundup.RefreshAsync());
        Assert.Equal(0, await _roundup.RefreshAsync());

        var status = _roundup.Status.ToDictionary(s => s.Url);
        Assert.Null(status["https://music.example/feed"].Problem);
        Assert.Equal("The site answered 404.", status["https://lego.example/feed"].Problem);
        Assert.Equal("The feed couldn't be reached.", status["https://cavs.example/feed"].Problem);
        Assert.Equal(2, (await _roundup.PicksAsync()).Count);
    }

    [Fact]
    public async Task Stories_about_your_collection_come_first_and_hidden_ones_stay_hidden()
    {
        await using (var db = _db.CreateDbContext())
        {
            var artist = new Artist { Name = "Mac Miller", SortName = "Miller, Mac" };
            var album = new Release { Title = "Swimming", MediaType = MediaType.Music, CreatedAt = _clock.Now };
            album.Artists.Add(new ReleaseArtist { Artist = artist });
            album.Copies.Add(new Copy { AddedAt = _clock.Now });
            var game = new Release { Title = "Tears of the Kingdom", MediaType = MediaType.Game, CreatedAt = _clock.Now };
            game.Copies.Add(new Copy { AddedAt = _clock.Now });
            db.Releases.AddRange(album, game);
            await db.SaveChangesAsync();
        }
        await _roundup.SaveFeedsAsync("Music | https://music.example/feed\nNintendo | https://nin.example/feed");
        _http.Pages["https://music.example/feed"] = (HttpStatusCode.OK, Rss(("A new band", "https://music.example/a"), ("Mac Miller tapes found", "https://music.example/b")));
        _http.Pages["https://nin.example/feed"] = (HttpStatusCode.OK, Rss(("Tears of the Kingdom speedrun record", "https://nin.example/a")));
        await _roundup.RefreshAsync();

        var interests = await _roundup.InterestsAsync();
        Assert.Contains(new Interest("Mac Miller", "on your shelf"), interests);
        Assert.Contains(new Interest("Tears of the Kingdom", "in your games"), interests);
        Assert.DoesNotContain(interests, i => i.Name == "Swimming");

        var picks = await _roundup.PicksAsync();
        Assert.Equal(["Mac Miller", "Tears of the Kingdom", null], picks.Select(p => p.Pick.Match?.Name));

        await _roundup.DismissAsync(picks[0].Id);
        Assert.DoesNotContain(await _roundup.PicksAsync(), p => p.Pick.Entry.Title == "Mac Miller tapes found");
        await _roundup.RefreshAsync();
        Assert.Equal(2, (await _roundup.PicksAsync()).Count);
    }

    [Fact]
    public async Task Saving_feeds_drops_stories_from_feeds_you_removed()
    {
        await _roundup.SaveFeedsAsync("Music | https://music.example/feed\nCavs | https://cavs.example/feed");
        _http.Pages["https://music.example/feed"] = (HttpStatusCode.OK, Rss(("Record", "https://music.example/a")));
        _http.Pages["https://cavs.example/feed"] = (HttpStatusCode.OK, Rss(("Cavs win", "https://cavs.example/a")));
        await _roundup.RefreshAsync();

        await _roundup.SaveFeedsAsync("Cavs | https://cavs.example/feed");
        Assert.Equal(["Cavs win"], (await _roundup.PicksAsync()).Select(p => p.Pick.Entry.Title));
    }
}
