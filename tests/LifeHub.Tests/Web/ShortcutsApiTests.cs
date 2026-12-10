using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using LifeHub.Web.Startup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Tests.Web;

/// <summary>The Shortcuts API is a security boundary, so it is tested through the real pipeline.</summary>
public sealed class ShortcutsApiTests : IClassFixture<ShortcutsApiTests.AppFactory>
{
    private readonly AppFactory _factory;

    public ShortcutsApiTests(AppFactory factory) => _factory = factory;

    [Fact]
    public async Task Reminders_can_be_created_listed_snoozed_and_done()
    {
        var client = Client(await _factory.CreateTokenAsync());

        var created = await client.PostAsJsonAsync("/api/v1/reminders", new { title = "Take out the bins", time = "00:00", repeat = "weekly" });
        Assert.True(created.StatusCode == HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var item = (await created.Content.ReadFromJsonAsync<ApiEndpoints.ReminderItem>())!;
        Assert.Equal("weekly", item.Repeat);
        Assert.Equal("due", item.Status);

        var due = (await client.GetFromJsonAsync<List<ApiEndpoints.ReminderItem>>("/api/v1/reminders"))!;
        Assert.Contains(due, r => r.Id == item.Id);

        var snoozed = await client.PostAsync($"/api/v1/reminders/{item.Id}/snooze?until=tomorrow", null);
        Assert.Equal(HttpStatusCode.OK, snoozed.StatusCode);
        Assert.DoesNotContain((await client.GetFromJsonAsync<List<ApiEndpoints.ReminderItem>>("/api/v1/reminders"))!, r => r.Id == item.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/reminders/{item.Id}/done", null)).StatusCode);
        var all = (await client.GetFromJsonAsync<List<ApiEndpoints.ReminderItem>>("/api/v1/reminders?all=true"))!;
        Assert.Equal("upcoming", all.Single(r => r.Id == item.Id).Status);    // weekly: moved to next week
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/reminders/999999/done", null)).StatusCode);
    }

    [Theory]
    [InlineData("{\"title\":\"\"}")]
    [InlineData("{\"title\":\"x\",\"date\":\"12/31/2026\"}")]
    [InlineData("{\"title\":\"x\",\"time\":\"9am\"}")]
    public async Task Bad_reminder_requests_are_refused(string json)
    {
        var client = Client(await _factory.CreateTokenAsync());
        var response = await client.PostAsync("/api/v1/reminders", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reminders_need_a_token_too() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/api/v1/reminders")).StatusCode);

    [Fact]
    public async Task Requests_without_a_token_get_401_not_a_login_redirect()
    {
        var response = await Client().GetAsync("/api/v1/music");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    [Fact]
    public async Task An_unknown_token_gets_401()
    {
        var client = Client("lh_" + new string('x', 43));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/pick")).StatusCode);
    }

    [Fact]
    public async Task A_valid_token_can_search_pick_and_log_a_play()
    {
        var client = Client(await _factory.CreateTokenAsync());

        var music = await client.GetFromJsonAsync<List<ApiEndpoints.MusicItem>>("/api/v1/music");
        Assert.NotNull(music);
        Assert.NotEmpty(music);

        var pick = await client.GetAsync("/api/v1/pick");
        Assert.Equal(HttpStatusCode.OK, pick.StatusCode);

        var logged = await client.PostAsJsonAsync("/api/v1/plays", new { releaseId = music[0].ReleaseId });
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);
        var body = await logged.Content.ReadFromJsonAsync<ApiEndpoints.LogPlayResponse>();
        Assert.Equal(music[0].Title, body!.Title);
    }

    [Fact]
    public async Task An_nfc_tap_is_counted_once_and_a_shortcut_play_every_time()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var music = (await client.GetFromJsonAsync<List<ApiEndpoints.MusicItem>>("/api/v1/music"))!;
        var id = music[^1].ReleaseId;

        var first = await (await client.PostAsJsonAsync("/api/v1/plays", new { releaseId = id, source = "nfcTag" })).Content.ReadFromJsonAsync<ApiEndpoints.LogPlayResponse>();
        var again = await (await client.PostAsJsonAsync("/api/v1/plays", new { releaseId = id, source = "nfcTag" })).Content.ReadFromJsonAsync<ApiEndpoints.LogPlayResponse>();
        Assert.False(first!.AlreadyLogged);
        Assert.True(again!.AlreadyLogged);
        Assert.Equal(first.PlayId, again.PlayId);

        // Without the tag source it's an ordinary Shortcut play, always added.
        var shortcut = await (await client.PostAsJsonAsync("/api/v1/plays", new { releaseId = id })).Content.ReadFromJsonAsync<ApiEndpoints.LogPlayResponse>();
        Assert.False(shortcut!.AlreadyLogged);
        Assert.NotEqual(first.PlayId, shortcut.PlayId);
    }

    [Fact]
    public async Task Logging_by_exact_title_works_and_an_ambiguous_title_is_refused()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var music = (await client.GetFromJsonAsync<List<ApiEndpoints.MusicItem>>("/api/v1/music"))!;

        var exact = await client.PostAsJsonAsync("/api/v1/plays", new { title = music[0].Title });
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);

        // A single letter matches several records: nothing is logged, the matches come back.
        var vague = await client.PostAsJsonAsync("/api/v1/plays", new { title = "a" });
        Assert.Equal(HttpStatusCode.Conflict, vague.StatusCode);

        var empty = await client.PostAsJsonAsync("/api/v1/plays", new { });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    [Fact]
    public async Task A_game_session_can_be_logged_with_its_length()
    {
        var client = Client(await _factory.CreateTokenAsync());
        await using (var db = await _factory.Services.GetRequiredService<IDbContextFactory<LifeHubDbContext>>().CreateDbContextAsync())
        {
            if (!await db.Releases.AnyAsync(r => r.Title == "Starfall Tactics"))
            {
                db.Releases.Add(new LifeHub.Core.MediaVault.Entities.Release
                {
                    Title = "Starfall Tactics", MediaType = LifeHub.Core.MediaVault.MediaType.Game, Platform = "Switch", GroupId = "test:starfall", CreatedAt = DateTime.UtcNow,
                    Copies = { new LifeHub.Core.MediaVault.Entities.Copy { AddedAt = DateTime.UtcNow } },
                });
                await db.SaveChangesAsync();
            }
        }

        var logged = await client.PostAsJsonAsync("/api/v1/plays", new { title = "Starfall Tactics", mediaType = "game", minutes = 45 });
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);
        Assert.Equal("Starfall Tactics", (await logged.Content.ReadFromJsonAsync<ApiEndpoints.LogPlayResponse>())!.Title);

        // Music is searched unless a game is asked for.
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/plays", new { title = "Starfall Tactics" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/plays", new { title = "Starfall Tactics", mediaType = "game", minutes = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/plays", new { title = "Starfall Tactics", mediaType = "game", minutes = 1441 })).StatusCode);
    }

    [Fact]
    public async Task A_revoked_token_stops_working()
    {
        var tokens = _factory.Services.GetRequiredService<ApiTokens>();
        var created = await tokens.CreateAsync("Revoke me");
        var client = Client(created.PlainText);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/music")).StatusCode);

        await tokens.RevokeAsync(created.Token.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/music")).StatusCode);
    }

    [Fact]
    public async Task The_api_is_off_in_demo_mode()
    {
        await using var demo = new AppFactory(demo: true);
        var token = await demo.CreateTokenAsync();
        var client = demo.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/music")).StatusCode);
    }

    [Fact]
    public async Task The_demo_creates_its_shared_sign_in_and_it_cannot_be_locked()
    {
        await using var demo = new AppFactory(demo: true);
        demo.CreateClient(); // starts the app

        using var scope = demo.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Microsoft.AspNetCore.Identity.IdentityUser>>();
        var user = await users.FindByEmailAsync(LifeHub.Web.Components.Shared.DemoAccount.Email);
        Assert.NotNull(user);
        Assert.True(await users.CheckPasswordAsync(user, LifeHub.Web.Components.Shared.DemoAccount.Password));
        Assert.False(await users.GetLockoutEnabledAsync(user));
    }

    [Fact]
    public async Task The_calendar_feed_opens_with_its_link_and_nothing_else()
    {
        var tokens = _factory.Services.GetRequiredService<ApiTokens>();
        var feed = await tokens.CreateAsync("Calendar", LifeHub.Core.Platform.ApiTokenScope.CalendarFeed);
        var client = Client();

        var ok = await client.GetAsync($"/feeds/calendar/{feed.PlainText}.ics");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("text/calendar", ok.Content.Headers.ContentType?.MediaType);
        Assert.True(ok.Headers.CacheControl?.Private);
        Assert.StartsWith("BEGIN:VCALENDAR", await ok.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/feeds/calendar/{feed.PlainText}.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/feeds/calendar/{await _factory.CreateTokenAsync()}.ics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(feed.PlainText).GetAsync("/api/v1/music")).StatusCode);

        await tokens.RevokeAsync(feed.Token.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/feeds/calendar/{feed.PlainText}.ics")).StatusCode);
    }

    [Fact]
    public async Task The_demo_has_no_calendar_feed()
    {
        await using var demo = new AppFactory(demo: true);
        var feed = await demo.Services.GetRequiredService<ApiTokens>().CreateAsync("Calendar", LifeHub.Core.Platform.ApiTokenScope.CalendarFeed);

        var response = await demo.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }).GetAsync($"/feeds/calendar/{feed.PlainText}.ics");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private HttpClient Client(string? token = null)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public sealed class AppFactory : WebApplicationFactory<Program>
    {
        private readonly bool _demo;
        private readonly string _root = Path.Combine(Path.GetTempPath(), "lifehub-api-" + Guid.NewGuid().ToString("N"));

        public AppFactory() : this(demo: false) { }

        internal AppFactory(bool demo) => _demo = demo;

        public async Task<string> CreateTokenAsync() =>
            (await Services.GetRequiredService<ApiTokens>().CreateAsync("Test")).PlainText;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Directory.CreateDirectory(_root);
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:LifeHub", $"Data Source={Path.Combine(_root, "test.db")};Pooling=False");
            builder.UseSetting("LifeHub:Database", "Sqlite");
            builder.UseSetting("LifeHub:StoragePath", Path.Combine(_root, "storage"));
            builder.UseSetting("LifeHub:Demo", _demo ? "true" : "false");
            builder.UseSetting("LifeHub:ExternalClients", "Fake");
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        }
    }
}
