using LifeHub.Core.Calendar;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>
/// Fictional tasks, projects, goals, habits and a day's schedule for the public demo, all relative to
/// today. Only used in demo mode: a real install starts empty (and can import the Command Center).
/// </summary>
public sealed class LifeOsSampleData(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public async Task EnsureSeededAsync(CancellationToken ct = default)
    {
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            if (await db.LifeTasks.AnyAsync(ct) || await db.Habits.AnyAsync(ct)) return;
        }
        await SeedAsync(ct);
    }

    public async Task ClearAsync(LifeHubDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        await db.HomeStorage.ExecuteDeleteAsync(ct);
        await db.GoalEntries.ExecuteDeleteAsync(ct);
        await db.Goals.ExecuteDeleteAsync(ct);
        await db.LifeTasks.ExecuteDeleteAsync(ct);
        await db.ProjectSteps.ExecuteDeleteAsync(ct);
        await db.Projects.ExecuteDeleteAsync(ct);
        await db.HabitLogs.ExecuteDeleteAsync(ct);
        await db.Habits.ExecuteDeleteAsync(ct);
        await db.ScheduleBlocks.ExecuteDeleteAsync(ct);
        await db.RoutineBlocks.ExecuteDeleteAsync(ct);
        await db.CheckIns.ExecuteDeleteAsync(ct);
        await db.WeeklyReviews.ExecuteDeleteAsync(ct);
        await db.Connections.ExecuteDeleteAsync(ct);
        await db.Decisions.ExecuteDeleteAsync(ct);
        await db.WorkWins.ExecuteDeleteAsync(ct);
        await db.StudyCards.ExecuteDeleteAsync(ct);
        await db.LearningSessions.ExecuteDeleteAsync(ct);
        await db.DailySkills.ExecuteDeleteAsync(ct);
        await db.LearningTopics.ExecuteDeleteAsync(ct);
        await db.Reminders.ExecuteDeleteAsync(ct);
        await db.DismissedInsights.ExecuteDeleteAsync(ct);
        await db.LinkedEvents.ExecuteDeleteAsync(ct);
        await db.LinkedCalendars.ExecuteDeleteAsync(ct);
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var zone = clock.LocalTimeZone;
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var monday = LifeOsViews.WeekStart(today);
        DateTime At(DateOnly day, int hour, int minute = 0) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), zone);

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var garden = new Project
        {
            Name = "Balcony herb garden", Area = "Home", State = ProjectState.Active, Priority = TaskPriority.High, CreatedAt = now,
            Outcome = "Fresh herbs all summer without buying any.", NextMilestone = "Planters built and soil in.", TargetDate = today.AddDays(45),
            Steps =
            [
                new() { Title = "Measure the balcony", Sequence = 1, State = StepState.Done, Phase = "Plan", CompletedAt = now.AddDays(-12) },
                new() { Title = "Pick five herbs that like shade", Sequence = 2, State = StepState.Done, Phase = "Plan", CompletedAt = now.AddDays(-6) },
                new() { Title = "Build two planters", Sequence = 3, State = StepState.Doing, Phase = "Build", EstimatedHours = 4 },
                new() { Title = "Set up a watering routine", Sequence = 4, State = StepState.Next, Phase = "Build" },
                new() { Title = "First harvest", Sequence = 5, Phase = "Grow" },
            ],
        };
        var portfolio = new Project
        {
            Name = "Portfolio site refresh", Area = "Career", State = ProjectState.Active, Priority = TaskPriority.Medium, CreatedAt = now,
            Outcome = "Three case studies anyone can skim in a minute.",
            Steps =
            [
                new() { Title = "Choose three projects", Sequence = 1, State = StepState.Done, CompletedAt = now.AddDays(-20) },
                new() { Title = "Write the first case study", Sequence = 2, State = StepState.Next },
                new() { Title = "Record a two-minute demo", Sequence = 3 },
                new() { Title = "Publish", Sequence = 4 },
            ],
        };
        var podcast = new Project { Name = "Podcast lineup tool", Area = "Personal", State = ProjectState.Someday, CreatedAt = now, Outcome = "A daily radio-style lineup." };
        db.Projects.AddRange(garden, portfolio, podcast);

        db.LifeTasks.AddRange(
            new LifeTask { Title = "Pay the electric bill", Area = "Money", State = TaskState.Next, Priority = TaskPriority.Top3, PlannedFor = today, DueDate = today.AddDays(1), EstimateMinutes = 5, CreatedAt = now },
            new LifeTask { Title = "Write the first case study", Area = "Career", State = TaskState.Next, Priority = TaskPriority.Top3, PlannedFor = today, EstimateMinutes = 90, Project = portfolio, CreatedAt = now },
            new LifeTask { Title = "Buy planter boards", Area = "Home", State = TaskState.Doing, Priority = TaskPriority.High, PlannedFor = today, EstimateMinutes = 45, Project = garden, CreatedAt = now },
            new LifeTask { Title = "Call about the car insurance quote", Area = "Money", State = TaskState.Next, PlannedFor = monday, EstimateMinutes = 20, CreatedAt = now },
            new LifeTask { Title = "Book a dentist check-up", Area = "Health", State = TaskState.Next, Priority = TaskPriority.Normal, PlannedFor = today, EstimateMinutes = 10, CreatedAt = now },
            new LifeTask { Title = "Morning stretch", Area = "Health", State = TaskState.Done, PlannedFor = today, EstimateMinutes = 15, CreatedAt = now, CompletedAt = At(today, 7, 30) },
            new LifeTask { Title = "Reply to the book club email", Area = "Personal", State = TaskState.Done, PlannedFor = today.AddDays(-1), EstimateMinutes = 10, CreatedAt = now, CompletedAt = now.AddDays(-1) },
            new LifeTask { Title = "Clean out the closet", Area = "Home", State = TaskState.Next, PlannedFor = monday.AddDays(-3), EstimateMinutes = 60, CreatedAt = now.AddDays(-5) },
            new LifeTask { Title = "Return library books", Area = "Personal", State = TaskState.Done, CompletedAt = now.AddDays(-2), CreatedAt = now.AddDays(-4) },
            new LifeTask { Title = "Plan a weekend hike", Area = "Personal", State = TaskState.Someday, CreatedAt = now },
            new LifeTask { Title = "Ask the landlord about the balcony rail", Area = "Home", State = TaskState.Waiting, WaitingOn = "Landlord", CreatedAt = now },
            new LifeTask { Title = "Sort receipts from the trip", Area = "Money", State = TaskState.Inbox, CreatedAt = now },
            // Repeating tasks (decision 061): one row now; finishing it makes the next.
            new LifeTask { Title = "Pay rent", Area = "Money", State = TaskState.Next, DueDate = FirstOfNextMonth(today), EstimateMinutes = 5, CreatedAt = now,
                RepeatUnit = RepeatUnit.Month, RepeatEvery = 1, RepeatFrom = RepeatFrom.Schedule, RepeatAnchor = FirstOfNextMonth(today) },
            new LifeTask { Title = "Change the furnace filter", Area = "Home", State = TaskState.Next, DueDate = today.AddDays(4), EstimateMinutes = 15, CreatedAt = now,
                RepeatUnit = RepeatUnit.Month, RepeatEvery = 3, RepeatFrom = RepeatFrom.Completion, RepeatAnchor = today.AddDays(4) },
            new LifeTask { Title = "Water the plants", Area = "Home", State = TaskState.Next, DueDate = today.AddDays(1), EstimateMinutes = 10, CreatedAt = now,
                RepeatUnit = RepeatUnit.Day, RepeatEvery = 3, RepeatFrom = RepeatFrom.Schedule, RepeatAnchor = today.AddDays(1) });

        // A sample weekly routine, the same wall-clock times every week.
        db.RoutineBlocks.AddRange(
            new RoutineBlock { Title = "Gym", Days = RoutineDays.Tuesday | RoutineDays.Thursday | RoutineDays.Saturday, Start = new TimeOnly(7, 30), End = new TimeOnly(8, 30), Kind = BlockKind.Recovery, Area = "Health", CreatedAt = now },
            new RoutineBlock { Title = "Evening walk", Days = RoutineDays.Every, Start = new TimeOnly(20, 0), End = new TimeOnly(20, 30), Kind = BlockKind.Recovery, Area = "Health", CreatedAt = now },
            new RoutineBlock { Title = "Read before bed", Days = RoutineDays.Every, Start = new TimeOnly(21, 45), End = new TimeOnly(22, 15), Kind = BlockKind.Routine, Area = "Personal", Notes = "Phone in the other room.", CreatedAt = now });

        var habits = new[] { ("Walk 20 minutes", 7, 0.8), ("Read 30 minutes", 7, 0.7), ("Strength training", 3, 0.45), ("Lights out by 11", 7, 0.6) };
        var order = 0;
        foreach (var (name, target, rate) in habits)
        {
            var habit = new Habit { Name = name, TargetPerWeek = target, SortOrder = ++order, CreatedAt = now.AddDays(-90) };
            // A steady, believable pattern rather than random noise, so the demo looks the same each day.
            // Reading picks up over the last two weeks, so Insights has a trend to show.
            for (var i = 1; i < 84; i++)
            {
                var r = order == 2 ? (i <= 14 ? 0.85 : 0.35) : rate;
                if ((i * 37 + order * 11) % 100 < r * 100) habit.Logs.Add(new HabitLog { Date = today.AddDays(-i) });
            }
            if (order <= 2) habit.Logs.Add(new HabitLog { Date = today });
            db.Habits.Add(habit);
        }

        var review = new Goal { Name = "Weekly review", Area = "Personal", Cadence = GoalCadence.Weekly, Target = 1, Unit = "review", CreatedAt = now };
        var books = new Goal { Name = "Read 24 books this year", Area = "Reading", Cadence = GoalCadence.Yearly, Target = 24, Unit = "books", CreatedAt = now };
        for (var i = 0; i < Math.Min(21, today.DayOfYear / 15); i++) books.Entries.Add(new GoalEntry { Date = new DateOnly(today.Year, 1, 1).AddDays(i * 15) });
        db.Goals.AddRange(
            review, books,
            new Goal { Name = "Grow my own herbs", Area = "Home", Project = garden, CreatedAt = now, Target = 1 },
            new Goal { Name = "House down payment", Area = "Money", FinanceGoal = "House down payment", Target = 20000, Unit = "$", CreatedAt = now });

        for (var d = -1; d <= 1; d++)
        {
            var day = today.AddDays(d);
            db.ScheduleBlocks.AddRange(
                new ScheduleBlock { Title = "Breakfast and plan the day", StartUtc = At(day, 7), EndUtc = At(day, 7, 30), Kind = BlockKind.Anchor, Area = "Personal", Energy = EnergyLevel.Low },
                new ScheduleBlock { Title = "Work", StartUtc = At(day, 8, 30), EndUtc = At(day, 12), Kind = BlockKind.Event, Area = "Work" },
                new ScheduleBlock { Title = "Lunch walk", StartUtc = At(day, 12), EndUtc = At(day, 12, 30), Kind = BlockKind.Recovery, Area = "Health", Energy = EnergyLevel.Low },
                new ScheduleBlock { Title = "Work", StartUtc = At(day, 12, 30), EndUtc = At(day, 17), Kind = BlockKind.Event, Area = "Work" },
                new ScheduleBlock { Title = d == 0 ? "Case study writing" : "Project time", StartUtc = At(day, 18), EndUtc = At(day, 19, 30), Kind = BlockKind.DeepWork, Area = "Career", Energy = EnergyLevel.High, Focus = "One section, then stop." },
                new ScheduleBlock { Title = "Wind down, lights out by 11", StartUtc = At(day, 22, 15), EndUtc = At(day, 22, 45), Kind = BlockKind.Routine, Area = "Health", Energy = EnergyLevel.Low });
        }

        db.CheckIns.AddRange(
            new CheckIn { Date = today.AddDays(-2), SleepHours = 6.5m, SleepQuality = 3, Energy = 3, Mood = 3, MovementMinutes = 25 },
            new CheckIn { Date = today.AddDays(-1), SleepHours = 7.5m, SleepQuality = 4, Energy = 4, Mood = 4, MovementMinutes = 40 });

        // Earlier weeks (15 to 40 days ago, clear of this week's board and review): check-ins and the
        // small tasks finished on those days, so Insights has enough history to compare.
        string[] chores = ["Tidy the desk", "Clear the inbox", "Meal prep", "Laundry", "Pay a bill", "Call a friend", "Water the plants"];
        for (var i = 15; i <= 40; i++)
        {
            var day = today.AddDays(-i);
            var rested = i % 3 != 0;
            db.CheckIns.Add(new CheckIn { Date = day, SleepHours = rested ? 7.5m : 6m, SleepQuality = rested ? 4 : 2, Energy = rested ? 4 : 2, Mood = rested ? 4 : 3, MovementMinutes = rested ? 35 : 10 });
            var done = rested ? 2 + i % 2 : 1;
            for (var n = 0; n < done; n++)
            {
                db.LifeTasks.Add(new LifeTask
                {
                    Title = chores[(i + n) % chores.Length], Area = "Home", State = TaskState.Done, EstimateMinutes = 20,
                    CreatedAt = At(day, 8), CompletedAt = At(day, 10 + n * 3),
                });
            }
        }

        db.Reminders.AddRange(
            new Reminder { Title = "Take the recycling out", Date = today, Time = new TimeOnly(7, 30), Repeat = ReminderRepeat.Weekly, CreatedAt = now },
            new Reminder { Title = "Check the car insurance renewal", Date = today.AddDays(-1), Link = "/finance/recurring", Notes = "Compare against the quote from the call.", CreatedAt = now },
            new Reminder { Title = "Water the herbs", Date = today.AddDays(1), Time = new TimeOnly(8, 0), Repeat = ReminderRepeat.Daily, CreatedAt = now },
            new Reminder { Title = "Pay rent", Date = new DateOnly(today.Year, today.Month, 1).AddMonths(1), Time = new TimeOnly(9, 0), Repeat = ReminderRepeat.Monthly, Link = "/finance/recurring", CreatedAt = now },
            new Reminder { Title = "Book club: bring the book back", Date = today.AddDays(3), Time = new TimeOnly(18, 30), CreatedAt = now },
            new Reminder { Title = "Order a birthday card for Sam", Date = today.AddDays(-3), CreatedAt = now, DoneAt = now.AddDays(-2) });

        // People, Journal and Study (decision 046). All fictional.
        db.Connections.AddRange(
            new Connection { Name = "Sam Ortega", Context = "College roommate", EveryDays = 30, LastContact = today.AddDays(-41), CreatedAt = now },
            new Connection { Name = "Priya Nair", Context = "Mentor from the first job", EveryDays = 90, LastContact = today.AddDays(-20), CreatedAt = now },
            new Connection { Name = "Landlord", Context = "Building manager", CreatedAt = now },
            new Connection { Name = "Grandma Rose", Context = "Family", EveryDays = 14, LastContact = today.AddDays(-9), CreatedAt = now });
        db.Decisions.AddRange(
            new DecisionEntry { Date = today.AddDays(-95), Title = "Switch to the later gym slot", Why = "Mornings kept getting cancelled by early meetings.", Expected = "Three sessions a week, most weeks.", ReviewOn = today.AddDays(-5), CreatedAt = now },
            new DecisionEntry { Date = today.AddDays(-40), Title = "Cancel the second streaming service", Why = "Watched it twice in three months.", Expected = "Save $16 a month without missing it.", ReviewOn = today.AddDays(50), CreatedAt = now },
            new DecisionEntry { Date = today.AddDays(-200), Title = "Buy records used before new", Why = "Most new pressings sound no better.", Expected = "Spend less per record.", ReviewOn = today.AddDays(-110), Outcome = "Average price paid dropped by about a third.", Verdict = DecisionVerdict.Good, ReviewedAt = now.AddDays(-108), CreatedAt = now });
        db.WorkWins.AddRange(
            new WorkWin { Date = today.AddDays(-3), Title = "Shipped the invoice export", Impact = "Finance stopped building it by hand each month.", Tag = "Billing", CreatedAt = now },
            new WorkWin { Date = today.AddDays(-19), Title = "Ran the onboarding session for two new hires", Tag = "Team", CreatedAt = now },
            new WorkWin { Date = today.AddDays(-47), Title = "Found the cause of the slow search", Impact = "Page load went from 4 s to under 1 s.", Tag = "Performance", CreatedAt = now },
            new WorkWin { Date = today.AddDays(-120), Title = "Wrote the incident checklist", Impact = "Used in both outages since.", Tag = "Process", CreatedAt = now });
        db.StudyCards.AddRange(
            new StudyCard { Deck = "Spanish", Front = "the bill (at a restaurant)", Back = "la cuenta", Box = 1, DueOn = today, CreatedAt = now },
            new StudyCard { Deck = "Spanish", Front = "to borrow", Back = "pedir prestado", Box = 2, DueOn = today, Reviews = 2, Lapses = 1, CreatedAt = now },
            new StudyCard { Deck = "Spanish", Front = "the weekend", Back = "el fin de semana", Box = 4, DueOn = today.AddDays(9), Reviews = 5, CreatedAt = now },
            new StudyCard { Deck = "SQL", Front = "Which runs first: WHERE or HAVING?", Back = "WHERE filters rows before grouping; HAVING filters groups after.", Box = 1, DueOn = today, CreatedAt = now },
            new StudyCard { Deck = "SQL", Front = "What does a LEFT JOIN keep?", Back = "Every row from the left table, with NULLs where the right has no match.", Box = 3, DueOn = today.AddDays(4), Reviews = 3, CreatedAt = now });

        // Learning (decision 062): a few days into the embedded track, plus one topic of your own.
        var track = EmbeddedTrack.Lessons;
        // The topic was yesterday's skill, so today's is the next lesson in the track, with its questions first (decision 069).
        var rust = new LearningTopic { Title = "Rust on a microcontroller", Area = "Languages", Notes = "Start with the Embedded Rust book's first chapters.", CreatedAt = now.AddDays(-2) };
        db.LearningTopics.Add(rust);
        await db.SaveChangesAsync(ct);
        db.DailySkills.Add(new DailySkill
        {
            Date = today.AddDays(-1), TopicId = rust.Id, Title = rust.Title, Area = rust.Area, Status = DailySkillStatus.Learned,
            ReadAt = now.AddDays(-1), AnsweredAt = now.AddDays(-1),
            Explanation = "Embedded Rust runs without the standard library, and a HAL crate wraps the chip's registers in safe types.",
        });
        db.LearningSessions.Add(new LearningSession { Date = today.AddDays(-1), Kind = LearningKind.Skill, Topic = rust.Title, Area = rust.Area, Minutes = 30, CreatedAt = now.AddDays(-1) });
        for (var i = 0; i < 4; i++)
        {
            // The first was learned over a week ago, so the demo has a lesson to explain again (decision 089).
            var back = i == 0 ? -9 : i - 5;
            var day = today.AddDays(back);
            var lesson = track[i];
            var known = i == 2;
            db.DailySkills.Add(new DailySkill
            {
                Date = day, SkillKey = lesson.Key, Title = lesson.Title, Area = lesson.Area, Status = known ? DailySkillStatus.Known : DailySkillStatus.Learned, AnsweredAt = now.AddDays(back),
                Explanation = i == 0 ? "volatile tells the compiler a variable can change outside the code it sees, like a register or a flag set in an ISR, so every read really happens. It does not make anything atomic." : null,
            });
            if (known) continue;
            db.LearningSessions.Add(new LearningSession { Date = day, Kind = LearningKind.Skill, Topic = lesson.Title, Area = lesson.Area, Minutes = 15 + 5 * i, CreatedAt = now.AddDays(i - 5) });
            db.StudyCards.AddRange(lesson.Cards.Select((c, n) => new StudyCard { Deck = Learning.TrackDeck, Front = c.Front, Back = c.Back, Box = n == 0 ? 2 : 1, DueOn = today.AddDays(n == 0 ? 2 : 0), Reviews = 1, CreatedAt = now.AddDays(i - 5) }));
        }
        db.LearningSessions.AddRange(
            new LearningSession { Date = today.AddDays(-2), Kind = LearningKind.Quiz, Topic = "Quiz", Minutes = 6, Right = 7, Total = 10, CreatedAt = now.AddDays(-2) },
            new LearningSession { Date = today.AddDays(-1), Kind = LearningKind.Other, Topic = "Read the FreeRTOS queue docs", Area = EmbeddedTrack.Rtos, Minutes = 25, Note = "FromISR variants and portYIELD_FROM_ISR.", CreatedAt = now.AddDays(-1) });

        // A linked calendar (decision 085), so the Week page shows what one looks like. The demo never reads a real link.
        var calendar = new LinkedCalendar { Name = "Sample calendar", Host = "calendar.example.com", CreatedAt = now, ReadAt = now, CheckedAt = now };
        LinkedEvent Timed(string title, DateOnly day, int hour, int minute, int minutes) => new()
        {
            Uid = "sample-" + title + day.DayNumber, Title = title, StartUtc = At(day, hour, minute), EndUtc = At(day, hour, minute).AddMinutes(minutes),
            StartDate = day, EndDate = day.AddDays(1), Busy = true,
        };
        var holiday = monday.AddDays(4);
        calendar.Events.AddRange(
        [
            Timed("Dentist", monday.AddDays(1), 15, 30, 45),
            Timed("Dinner with Sam", monday.AddDays(2), 19, 0, 90),
            Timed("Haircut", monday.AddDays(5), 10, 0, 30),
            new LinkedEvent
            {
                Uid = "sample-day-off", Title = "Day off", StartUtc = At(holiday, 0), EndUtc = At(holiday.AddDays(1), 0), AllDay = true,
                StartDate = holiday, EndDate = holiday.AddDays(1), Busy = false,
            },
        ]);
        calendar.EventCount = calendar.Events.Count;
        db.LinkedCalendars.Add(calendar);

        await db.SaveChangesAsync(ct);
    }

    private static DateOnly FirstOfNextMonth(DateOnly day) => new DateOnly(day.Year, day.Month, 1).AddMonths(1);
}
