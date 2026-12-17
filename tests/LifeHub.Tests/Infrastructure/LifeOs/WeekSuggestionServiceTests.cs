using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

/// <summary>Adding, dismissing and the settings for Week page suggestions (decision 066).</summary>
public sealed class WeekSuggestionServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    // Monday, Dec 14 2026, 8 AM.
    private readonly ZonedClock _clock = new(new DateTime(2026, 12, 14, 8, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Utc);
    private readonly LifeOsService _life;

    public WeekSuggestionServiceTests() =>
        _life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);

    public void Dispose() => _db.Dispose();

    private async Task<IReadOnlyList<Suggestion>> SuggestAsync()
    {
        var weekStart = LifeOsViews.WeekStart(_life.Today);
        var tasks = await _life.TasksAsync(1);
        var blocks = await _life.BlocksAsync(weekStart.AddDays(-1), weekStart.AddDays(7));
        var routine = await _life.RoutineAsync();
        var plan = LifeOsViews.Week(tasks, blocks, routine, weekStart, _life.Today, _life.Zone, _life.NowUtc);
        return await _life.SuggestionsAsync(plan, routine);
    }

    [Fact]
    public async Task Adding_a_weekly_suggestion_puts_it_in_the_routine_and_it_stops_showing()
    {
        var wind = (await SuggestAsync()).Single(s => s.Key == "routine:winddown");
        var message = await _life.AddSuggestionAsync(wind);
        Assert.StartsWith("Added Read to wind down to your routine", message, StringComparison.Ordinal);

        var routine = await _life.RoutineAsync();
        var block = Assert.Single(routine, r => r.Title == "Read to wind down");
        Assert.Equal(RoutineDays.Every, block.Days);
        Assert.Equal(new TimeOnly(22, 15), block.Start);
        Assert.Equal(BlockKind.Recovery, block.Kind);
        Assert.DoesNotContain(await SuggestAsync(), s => s.Kind == SuggestionKind.WindDown);
    }

    [Fact]
    public async Task Adding_a_hobby_puts_a_block_on_that_day()
    {
        var hobby = (await SuggestAsync()).First(s => s.Kind == SuggestionKind.Hobby);
        await _life.AddSuggestionAsync(hobby);
        var blocks = await _life.BlocksAsync(hobby.Date!.Value, hobby.Date.Value);
        var block = Assert.Single(blocks);
        Assert.Equal(hobby.Title, block.Title);
        Assert.Equal(BlockKind.Recovery, block.Kind);
        Assert.Equal(hobby.Date.Value.ToDateTime(hobby.Start!.Value), block.StartUtc);
        var after = await SuggestAsync();
        Assert.DoesNotContain(after, s => s.Key == hobby.Key);
        // One of the week's two hobby evenings is used, so only one more is offered.
        Assert.Single(after, s => s.Kind == SuggestionKind.Hobby);
    }

    [Fact]
    public async Task Planning_a_suggested_task_gives_it_that_day()
    {
        var task = await _life.AddTaskAsync("Renew passport", 45, null);
        var suggestion = (await SuggestAsync()).Single(s => s.Kind == SuggestionKind.Task);
        Assert.Equal(task.Id, suggestion.TaskId);
        Assert.Equal("Renew passport is planned for Tuesday.", await _life.AddSuggestionAsync(suggestion));
        await using var db = _db.CreateDbContext();
        Assert.Equal(new DateOnly(2026, 12, 15), (await db.LifeTasks.SingleAsync()).PlannedFor);
    }

    [Fact]
    public async Task Dismissed_suggestions_stay_gone_until_brought_back()
    {
        var first = await SuggestAsync();
        var exercise = first.Single(s => s.Key == "routine:exercise");
        await _life.DismissSuggestionAsync(exercise.Key);
        var after = await SuggestAsync();
        Assert.DoesNotContain(after, s => s.Key == exercise.Key);

        await _life.ResetSuggestionsAsync();
        Assert.Contains(await SuggestAsync(), s => s.Key == exercise.Key);
        Assert.Empty(await _life.HandledSuggestionsAsync());
    }

    [Fact]
    public async Task Settings_are_saved_tidied_and_can_turn_suggestions_off()
    {
        Assert.Equal(new SuggestionPrefs().Hobbies, (await _life.SuggestionPrefsAsync()).Hobbies);
        var saved = await _life.SaveSuggestionPrefsAsync(new SuggestionPrefs
        {
            Bedtime = new TimeOnly(22, 30), EveningStart = new TimeOnly(19, 0), ExerciseDays = 4, Hobbies = ["LEGO", " Guitar ", "lego"],
        });
        Assert.Equal(["LEGO", "Guitar"], saved.Hobbies);
        var read = await _life.SuggestionPrefsAsync();
        Assert.Equal(new TimeOnly(22, 30), read.Bedtime);
        Assert.Equal(new TimeOnly(19, 0), read.EveningStart);
        Assert.Equal(4, read.ExerciseDays);
        Assert.Equal(["LEGO", "Guitar"], read.Hobbies);
        Assert.Contains(await SuggestAsync(), s => s.Kind == SuggestionKind.Hobby && s.Title is "LEGO" or "Guitar");

        await _life.SaveSuggestionPrefsAsync(read with { Enabled = false });
        Assert.Empty(await SuggestAsync());
    }

    [Fact]
    public async Task A_damaged_setting_falls_back_to_the_defaults()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        await settings.SetAsync(LifeOsService.SuggestionPrefsKey, "{not json");
        await settings.SetAsync(LifeOsService.SuggestionsHandledKey, "[1,");
        Assert.True((await _life.SuggestionPrefsAsync()).Enabled);
        Assert.Empty(await _life.HandledSuggestionsAsync());
    }

    [Fact]
    public async Task Keys_from_weeks_long_gone_are_dropped_when_a_new_one_is_saved()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        await settings.SetAsync(LifeOsService.SuggestionsHandledKey, "[\"2026-09-07:hobby:2026-09-08\",\"2026-12-07:hobby:2026-12-08\",\"routine:exercise\"]");
        await _life.DismissSuggestionAsync("2026-12-14:hobby:2026-12-15");
        var handled = await _life.HandledSuggestionsAsync();
        Assert.Equal(["2026-12-07:hobby:2026-12-08", "2026-12-14:hobby:2026-12-15", "routine:exercise"], handled.Order(StringComparer.Ordinal));
    }

    private sealed class ZonedClock(DateTime utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
