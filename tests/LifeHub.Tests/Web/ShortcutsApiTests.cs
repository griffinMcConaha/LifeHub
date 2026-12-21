using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.LifeOs;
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
    public async Task Health_sleep_lines_and_exercise_fill_the_check_in()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();
        var date = life.Today.AddDays(-2);
        var night = date.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var morning = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var lines = $"{night}T23:00:00Z|{morning}T03:00:00Z|Core\n{morning}T02:00:00Z|{morning}T06:30:00Z|Deep\nnonsense";

        var response = await client.PostAsJsonAsync("/api/v1/health", new { date = morning, sleepText = lines, exerciseMinutes = 35 });
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = (await response.Content.ReadFromJsonAsync<ApiEndpoints.HealthResponse>())!;
        Assert.Equal(morning, body.Date);
        Assert.Equal(1, body.Skipped);
        // The stages also give sleep quality (decision 082): 7.5 hours with no wake is 5.
        Assert.Equal(["sleep", "movement", "sleep quality"], body.Saved);
        Assert.Equal(5, body.SleepQuality);

        var c = (await life.CheckInAsync(date))!;
        Assert.True(c.SleepFromHealth && c.MovementFromHealth);
        Assert.Equal(35, c.MovementMinutes);
    }

    [Fact]
    public async Task Health_keeps_numbers_you_typed()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();
        var date = life.Today.AddDays(-3);
        await life.SaveCheckInAsync(new LifeHub.Core.LifeOs.CheckIn { Date = date, SleepHours = 6m, Energy = 3 });

        var response = await client.PostAsJsonAsync("/api/v1/health", new { date = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), sleepHours = 7.4, exerciseMinutes = 20 });
        var body = (await response.Content.ReadFromJsonAsync<ApiEndpoints.HealthResponse>())!;
        Assert.Equal(["sleep"], body.Kept);
        Assert.Equal(6m, body.SleepHours);
        Assert.Equal(20, body.MovementMinutes);
    }

    [Fact]
    public async Task Health_sets_sleep_quality_from_stages_and_keeps_heart_readings()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();
        var date = life.Today.AddDays(-4);
        var night = date.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var morning = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var lines = $"{night}T23:00:00Z|{morning}T07:00:00Z|Core";

        var response = await client.PostAsJsonAsync("/api/v1/health", new { date = morning, sleepText = lines, restingHeartRate = 54.4, hrv = 61.7 });
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = (await response.Content.ReadFromJsonAsync<ApiEndpoints.HealthResponse>())!;
        Assert.Equal(5, body.SleepQuality);
        Assert.Contains("sleep quality", body.Saved);

        var c = (await life.CheckInAsync(date))!;
        Assert.True(c.SleepQualityFromHealth);
        Assert.Equal((54, 62), (c.RestingHeartRate!.Value, c.HeartRateVariability!.Value));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"sleepText\":\"\"}")]
    [InlineData("{\"exerciseMinutes\":-5}")]
    [InlineData("{\"exerciseMinutes\":5000}")]
    [InlineData("{\"sleepHours\":30}")]
    [InlineData("{\"date\":\"12/31/2026\",\"exerciseMinutes\":10}")]
    [InlineData("{\"date\":\"2099-01-01\",\"exerciseMinutes\":10}")]
    [InlineData("{\"date\":\"2020-01-01\",\"exerciseMinutes\":10}")]
    [InlineData("{\"restingHeartRate\":5}")]
    [InlineData("{\"hrv\":0}")]
    [InlineData("{\"hrv\":900}")]
    public async Task Bad_or_empty_health_sends_are_refused_and_change_nothing(string json)
    {
        var client = Client(await _factory.CreateTokenAsync());
        var response = await client.PostAsync("/api/v1/health", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Health_needs_a_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync("/api/v1/health", new { exerciseMinutes = 10 })).StatusCode);

    [Fact]
    public async Task A_task_goes_to_the_inbox_or_onto_today()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();

        var inbox = await client.PostAsJsonAsync("/api/v1/tasks", new { title = "  Call the landlord  " });
        Assert.True(inbox.StatusCode == HttpStatusCode.OK, await inbox.Content.ReadAsStringAsync());
        var a = (await inbox.Content.ReadFromJsonAsync<ApiEndpoints.TaskItem>())!;
        Assert.Equal("Call the landlord", a.Title);
        Assert.Equal("Inbox", a.State);
        Assert.Null(a.PlannedFor);

        var due = life.Today.AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var today = await client.PostAsJsonAsync("/api/v1/tasks", new { title = "Read the article", today = true, due, minutes = 20, link = "https://example.com/post?id=4" });
        var b = (await today.Content.ReadFromJsonAsync<ApiEndpoints.TaskItem>())!;
        Assert.Equal("Next", b.State);
        Assert.Equal(life.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), b.PlannedFor);
        Assert.Equal(due, b.Due);

        var stored = (await life.TaskAsync(b.Id))!;
        Assert.Equal(20, stored.EstimateMinutes);
        Assert.Equal("https://example.com/post?id=4", stored.Link);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"title\":\"  \"}")]
    [InlineData("{\"title\":\"x\",\"due\":\"12/31/2026\"}")]
    [InlineData("{\"title\":\"x\",\"minutes\":0}")]
    [InlineData("{\"title\":\"x\",\"link\":\"javascript:alert(1)\"}")]
    [InlineData("{\"title\":\"x\",\"link\":\"not a link\"}")]
    public async Task Bad_task_requests_are_refused(string json)
    {
        var client = Client(await _factory.CreateTokenAsync());
        var response = await client.PostAsync("/api/v1/tasks", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_habit_is_marked_done_by_the_start_of_its_name_and_stays_done()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var habit = await life.AddHabitAsync($"Gym{tag} session", 3);

        var first = await client.PostAsJsonAsync("/api/v1/habits/done", new { name = $"gym{tag}" });
        Assert.True(first.StatusCode == HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var a = (await first.Content.ReadFromJsonAsync<ApiEndpoints.HabitDoneResponse>())!;
        Assert.Equal(habit.Id, a.Id);
        Assert.False(a.AlreadyDone);

        // Running the Shortcut again never unmarks it, unlike tapping the chip.
        var again = (await (await client.PostAsJsonAsync("/api/v1/habits/done", new { name = $"Gym{tag} session" })).Content.ReadFromJsonAsync<ApiEndpoints.HabitDoneResponse>())!;
        Assert.True(again.AlreadyDone);
        var logs = (await life.HabitsAsync()).Single(h => h.Id == habit.Id).Logs;
        Assert.Single(logs, l => l.Date == life.Today);
    }

    [Fact]
    public async Task A_habit_name_that_fits_two_or_none_changes_nothing()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var life = _factory.Services.GetRequiredService<LifeOsService>();
        var tag = Guid.NewGuid().ToString("N")[..8];
        await life.AddHabitAsync($"Read{tag} fiction", 7);
        await life.AddHabitAsync($"Read{tag} news", 7);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/habits/done", new { name = $"Read{tag}" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/habits/done", new { name = $"Swim{tag}" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/habits/done", new { name = $"Read{tag} news", date = "2099-01-01" })).StatusCode);
        Assert.DoesNotContain((await life.HabitsAsync()).Where(h => h.Name.StartsWith($"Read{tag}")), h => h.Logs.Count > 0);
    }

    [Fact]
    public async Task Tasks_and_habits_need_a_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync("/api/v1/tasks", new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync("/api/v1/habits/done", new { name = "x" })).StatusCode);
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
    public async Task A_logged_play_shows_on_the_next_read_of_the_shared_library()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var music = (await client.GetFromJsonAsync<List<ApiEndpoints.MusicItem>>("/api/v1/music"))!;
        var never = music.FirstOrDefault(m => m.LastPlayed is null) ?? music[0];

        var logged = await client.PostAsJsonAsync("/api/v1/plays", new { releaseId = never.ReleaseId });
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);

        var after = (await client.GetFromJsonAsync<List<ApiEndpoints.MusicItem>>("/api/v1/music"))!;
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(today, after.Single(m => m.ReleaseId == never.ReleaseId).LastPlayed);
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
    public async Task A_win_is_logged_for_today_or_a_day_given()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var today = _factory.Services.GetRequiredService<LifeOsLogsService>().Today;

        var created = await client.PostAsJsonAsync("/api/v1/wins", new { title = "Shipped the restore test fix", impact = "Main went green", tag = "LifeHub" });
        Assert.True(created.StatusCode == HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var win = (await created.Content.ReadFromJsonAsync<ApiEndpoints.WinItem>())!;
        Assert.Equal(today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), win.Date);
        Assert.Equal("LifeHub", win.Tag);

        var earlier = today.AddDays(-3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var dated = (await (await client.PostAsJsonAsync("/api/v1/wins", new { title = "Led the design review", date = earlier })).Content.ReadFromJsonAsync<ApiEndpoints.WinItem>())!;
        Assert.Equal(earlier, dated.Date);

        var wins = await _factory.Services.GetRequiredService<LifeOsLogsService>().WinsAsync();
        Assert.Contains(wins, w => w.Id == win.Id && w.Impact == "Main went green");
    }

    [Theory]
    [InlineData("{\"title\":\"\"}")]
    [InlineData("{\"title\":\"x\",\"date\":\"12/31/2026\"}")]
    [InlineData("{\"title\":\"x\",\"date\":\"2999-01-01\"}")]
    public async Task Bad_win_requests_are_refused(string json)
    {
        var client = Client(await _factory.CreateTokenAsync());
        var response = await client.PostAsync("/api/v1/wins", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_decision_is_logged_with_a_day_to_look_back()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var today = _factory.Services.GetRequiredService<LifeOsLogsService>().Today;
        static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var standard = (await (await client.PostAsJsonAsync("/api/v1/decisions", new { title = "Move the server to the bigger free VM", why = "Room for the photo model" })).Content.ReadFromJsonAsync<ApiEndpoints.DecisionItem>())!;
        Assert.Equal(Day(today), standard.Date);
        Assert.Equal(Day(today.AddDays(90)), standard.ReviewOn);

        var soon = (await (await client.PostAsJsonAsync("/api/v1/decisions", new { title = "Try the 4B model", reviewInDays = 14 })).Content.ReadFromJsonAsync<ApiEndpoints.DecisionItem>())!;
        Assert.Equal(Day(today.AddDays(14)), soon.ReviewOn);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/decisions", new { title = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/decisions", new { title = "x", reviewInDays = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/decisions", new { title = "x", reviewInDays = ApiEndpoints.MaxReviewInDays + 1 })).StatusCode);
    }

    [Fact]
    public async Task Talking_to_someone_marks_today_and_an_ambiguous_name_changes_nothing()
    {
        var client = Client(await _factory.CreateTokenAsync());
        var logs = _factory.Services.GetRequiredService<LifeOsLogsService>();
        var marcus = await logs.AddConnectionAsync("Marcus Tellwright", null, 30, null);
        var nair = await logs.AddConnectionAsync("Odalys Nair", null, 30, null);
        var shah = await logs.AddConnectionAsync("Odalys Shah", null, 30, null);

        var byFirst = await client.PostAsJsonAsync("/api/v1/people/talked", new { name = "marcus" });
        Assert.True(byFirst.StatusCode == HttpStatusCode.OK, await byFirst.Content.ReadAsStringAsync());
        var person = (await byFirst.Content.ReadFromJsonAsync<ApiEndpoints.PersonItem>())!;
        Assert.Equal(marcus.Id, person.Id);
        Assert.Equal(logs.Today, (await logs.ConnectionsAsync()).Single(c => c.Id == marcus.Id).LastContact);

        // Two people called Odalys: nothing is changed, both come back.
        var vague = await client.PostAsJsonAsync("/api/v1/people/talked", new { name = "Odalys" });
        Assert.Equal(HttpStatusCode.Conflict, vague.StatusCode);
        var people = await logs.ConnectionsAsync();
        Assert.Null(people.Single(c => c.Id == nair.Id).LastContact);
        Assert.Null(people.Single(c => c.Id == shah.Id).LastContact);

        var full = await client.PostAsJsonAsync("/api/v1/people/talked", new { name = "Odalys Shah" });
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.Equal(shah.Id, (await full.Content.ReadFromJsonAsync<ApiEndpoints.PersonItem>())!.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/people/talked", new { name = "Nobody Atall" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/people/talked", new { name = " " })).StatusCode);
    }

    [Fact]
    public async Task Today_reads_out_what_needs_a_moment()
    {
        var client = Client(await _factory.CreateTokenAsync());
        await _factory.Services.GetRequiredService<LifeOsLogsService>().AddConnectionAsync("Wendeline Okoro", null, 14, null);

        var today = (await client.GetFromJsonAsync<ApiEndpoints.TodayResponse>("/api/v1/today"))!;

        Assert.Contains(today.Lines, l => l.Title.Contains("reach out", StringComparison.Ordinal));
        Assert.EndsWith(".", today.Summary, StringComparison.Ordinal);
        Assert.Contains("reach out", today.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/v1/wins")]
    [InlineData("/api/v1/decisions")]
    [InlineData("/api/v1/people/talked")]
    public async Task The_log_calls_need_a_token(string path) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync(path, new { title = "x", name = "x" })).StatusCode);

    [Fact]
    public async Task Today_needs_a_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/api/v1/today")).StatusCode);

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
