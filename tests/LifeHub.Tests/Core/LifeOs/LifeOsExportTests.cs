using System.Text.Json;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class LifeOsExportTests
{
    private static readonly DateTime Created = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static LifeOsExportData Sample()
    {
        var project = new Project { Id = 1, Name = "Herb garden", CreatedAt = Created, Steps = [new ProjectStep { Title = "Buy boards", Sequence = 1, State = StepState.Done }] };
        return new LifeOsExportData(
            [new LifeTask { Id = 2, Title = "=HYPERLINK(\"x\")", Project = project, ProjectId = 1, DueDate = new DateOnly(2026, 12, 11), CreatedAt = Created, Notes = "line one, \"two\"" }],
            [project],
            [new Goal { Id = 3, Name = "Read 12 books", Target = 12, CreatedAt = Created, Entries = [new GoalEntry { Date = new DateOnly(2026, 11, 3), Amount = 1 }] }],
            [new Habit { Name = "Stretch", TargetPerWeek = 5, CreatedAt = Created, Logs = [new HabitLog { Date = new DateOnly(2026, 12, 2) }, new HabitLog { Date = new DateOnly(2026, 12, 1) }] }],
            [new ScheduleBlock { Title = "Deep work", StartUtc = Created, EndUtc = Created.AddHours(2), Kind = BlockKind.DeepWork }],
            [new CheckIn { Date = new DateOnly(2026, 12, 8), SleepHours = 7.5m }],
            [new WeeklyReview { WeekOf = new DateOnly(2026, 11, 30), FinishedAt = Created, Priority1 = "Ship it", Priority3 = "Rest" }],
            [new Reminder { Title = "Renew passport", Date = new DateOnly(2027, 1, 5), Repeat = ReminderRepeat.Yearly, CreatedAt = Created }]);
    }

    [Fact]
    public void Json_holds_every_stored_fact_and_no_derived_ones()
    {
        using var doc = JsonDocument.Parse(LifeOsExport.Json(Sample(), Created));
        var root = doc.RootElement;
        Assert.Equal("lifehub-lifeos-export", root.GetProperty("format").GetString());
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("2026-12-11", root.GetProperty("tasks")[0].GetProperty("due").GetString());
        Assert.Equal("Done", root.GetProperty("projects")[0].GetProperty("steps")[0].GetProperty("state").GetString());
        Assert.Equal(1, root.GetProperty("goals")[0].GetProperty("entries").GetArrayLength());
        Assert.Equal(["2026-12-01", "2026-12-02"], root.GetProperty("habits")[0].GetProperty("doneOn").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["Ship it", "Rest"], root.GetProperty("weeklyReviews")[0].GetProperty("priorities").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Yearly", root.GetProperty("reminders")[0].GetProperty("repeat").GetString());
        Assert.Equal(7.5m, root.GetProperty("checkIns")[0].GetProperty("sleepHours").GetDecimal());
        // Worked-out values (progress, streaks, status) are left for the reader.
        Assert.DoesNotContain("progress", root.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("streak", root.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Tasks_csv_quotes_and_defuses_formulas()
    {
        var lines = LifeOsExport.TasksCsv(Sample().Tasks).Split("\r\n");
        Assert.Equal(string.Join(',', LifeOsExport.TaskHeader), lines[0]);
        Assert.StartsWith("\"'=HYPERLINK(\"\"x\"\")\",Inbox,Normal,,Herb garden,2026-12-11,", lines[1], StringComparison.Ordinal);
        Assert.EndsWith(",2026-11-01,,\"line one, \"\"two\"\"\",,,,,", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Repeats_and_the_weekly_routine_are_exported()
    {
        var rent = new LifeTask
        {
            Id = 9, Title = "Pay rent", DueDate = new DateOnly(2027, 1, 1), CreatedAt = Created, GoalId = 3, RepeatedFromId = 8,
            RepeatUnit = RepeatUnit.Month, RepeatEvery = 1, RepeatFrom = RepeatFrom.Schedule, RepeatAnchor = new DateOnly(2026, 12, 1),
        };
        var data = Sample() with { Tasks = [rent] };
        data = data with
        {
            Routine = [new RoutineBlock { Title = "Gym", Days = RoutineDays.Monday | RoutineDays.Friday, Start = new TimeOnly(16, 0), End = new TimeOnly(17, 0), CreatedAt = Created }],
        };
        using var doc = JsonDocument.Parse(LifeOsExport.Json(data, Created));
        var task = doc.RootElement.GetProperty("tasks")[0];
        Assert.Equal("Month", task.GetProperty("repeat").GetProperty("unit").GetString());
        Assert.Equal("2026-12-01", task.GetProperty("repeat").GetProperty("anchor").GetString());
        Assert.Equal(8, task.GetProperty("repeatedFromId").GetInt32());
        Assert.Equal(3, task.GetProperty("goalId").GetInt32());
        var gym = doc.RootElement.GetProperty("routine")[0];
        Assert.Equal("Monday, Friday", gym.GetProperty("days").GetString());
        Assert.Equal("16:00:00", gym.GetProperty("start").GetString());

        var csv = LifeOsExport.TasksCsv([rent]).Split("\r\n");
        Assert.EndsWith(",Every month on the 1st,,,,", csv[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_off_task_has_no_repeat_in_the_export()
    {
        using var doc = JsonDocument.Parse(LifeOsExport.Json(Sample(), Created));
        Assert.False(doc.RootElement.GetProperty("tasks")[0].TryGetProperty("repeat", out _));
    }
}
