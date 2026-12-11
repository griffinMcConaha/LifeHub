using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.Insights;

public sealed class YearReviewTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    private static YearInputs Inputs(int year = 2026, IReadOnlyList<LifeTask>? tasks = null, IReadOnlyList<YearPlay>? plays = null,
        IReadOnlyList<YearCopy>? copies = null, FinanceSnapshot? money = null, IReadOnlyList<Habit>? habits = null, IReadOnlyList<CheckIn>? nights = null) =>
        new(year, Today, TimeZoneInfo.Utc, tasks ?? [], habits ?? [], [], nights ?? [], plays ?? [], copies ?? [], money);

    private static LifeTask Done(int month, int day) => new() { Title = "t", State = TaskState.Done, CompletedAt = new DateTime(2026, month, day, 12, 0, 0, DateTimeKind.Utc) };

    [Fact]
    public void An_empty_year_says_so()
    {
        var r = YearReviews.Build(Inputs());
        Assert.True(r.IsEmpty);
        Assert.Equal("Nothing logged in 2026 yet.", r.Summary);
        Assert.Equal(12, r.Months.Count);   // through December, today's month
    }

    [Fact]
    public void The_current_year_runs_to_today_and_a_past_year_to_december()
    {
        var r = YearReviews.Build(Inputs(tasks: [Done(3, 1), Done(3, 9), Done(7, 4), Done(12, 20)]));
        Assert.True(r.SoFar);
        Assert.Equal("3 tasks finished.", r.Summary);
        Assert.Equal("You finished 3 tasks, the most in March (2).", r.Sections.Single(s => s.Module == "LifeOS").Lines[0]);
        Assert.Equal(2, r.Months[2].TasksDone);

        var past = YearReviews.Build(Inputs(year: 2025));
        Assert.False(past.SoFar);
        Assert.Equal(12, past.Months.Count);
    }

    [Fact]
    public void Media_counts_plays_records_and_spend()
    {
        var plays = new[]
        {
            new YearPlay(new DateTime(2026, 2, 1, 20, 0, 0), "Night Shift", "Mira Okafor"),
            new YearPlay(new DateTime(2026, 2, 3, 20, 0, 0), "Night Shift", "Mira Okafor"),
            new YearPlay(new DateTime(2026, 5, 3, 20, 0, 0), "Tidewater", "Ada Brightwater Quartet"),
            new YearPlay(new DateTime(2025, 12, 31, 20, 0, 0), "Old year", "Someone"),
        };
        var copies = new[] { new YearCopy(new DateTime(2026, 4, 1), "Night Shift", "Mira Okafor", 32m), new YearCopy(new DateTime(2026, 6, 1), "Tidewater", "Ada", null) };

        var media = YearReviews.Build(Inputs(plays: plays, copies: copies)).Sections.Single(s => s.Module == "MediaVault");

        Assert.Equal(
        [
            "You added 2 records to the library, $32 paid for the 1 with a price noted.",
            "You logged 3 plays across 2 records.",
            "Most played: Night Shift by Mira Okafor (twice).",
        ], media.Lines);
    }

    [Fact]
    public void Finance_sums_the_year_and_net_worth_change()
    {
        FinanceTransaction Spend(int month, string category, decimal amount) =>
            new(0, new DateOnly(2026, month, 5), "x", amount, "Expense", category, null, null, false, true, null, amount, "Wants", null);
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = [Spend(1, "Rent", 1400m), Spend(2, "Rent", 1400m), Spend(2, "Groceries", 300m), Spend(3, "Groceries", 250m), Spend(3, "Rent", 1400m)],
            NetWorth = [new(new DateOnly(2026, 1, 1), 0, 0, 10_000m, null), new(new DateOnly(2026, 11, 1), 0, 0, 14_500m, null), new(new DateOnly(2025, 6, 1), 0, 0, 1m, null)],
        };

        var r = YearReviews.Build(Inputs(money: money));
        var lines = r.Sections.Single(s => s.Module == "Finance").Lines;

        Assert.Equal("You spent $4,750, most on Rent ($4,200) and Groceries ($550).", lines[0]);
        Assert.Equal("Highest spending: February ($1,700). Lowest: January ($1,400).", lines[1]);
        Assert.Equal("Net worth went from $10,000 in January to $14,500 in November, up $4,500.", lines[2]);
        Assert.Equal(1700m, r.Months[1].Spent);
        Assert.Null(r.Months[5].Spent);
        Assert.EndsWith("$4,750 spent.", r.Summary);
    }

    [Fact]
    public void A_month_of_net_refunds_is_reported_not_called_the_lowest()
    {
        FinanceTransaction Spend(int month, decimal amount) =>
            new(0, new DateOnly(2026, month, 5), "x", amount, "Expense", "Rent", null, null, false, true, null, amount, "Wants", null);
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = [Spend(1, 900m), Spend(2, 1200m), Spend(3, 1000m), Spend(4, -300m), Spend(12, 50m)],
        };

        var lines = YearReviews.Build(Inputs(money: money)).Sections.Single(s => s.Module == "Finance").Lines;

        // December is in progress, so its $50 is not the lowest month either.
        Assert.Contains("Highest spending: February ($1,200). Lowest: January ($900).", lines);
        Assert.Contains("In April, refunds and reimbursements exceeded spending by $300.", lines);
    }

    [Fact]
    public void Habits_and_sleep_need_enough_to_go_on()
    {
        var walk = new Habit { Name = "Walk" };
        walk.Logs.AddRange(Enumerable.Range(1, 40).Select(i => new HabitLog { Date = new DateOnly(2026, 1, 1).AddDays(i) }));
        var read = new Habit { Name = "Read" };
        read.Logs.AddRange(Enumerable.Range(1, 12).Select(i => new HabitLog { Date = new DateOnly(2026, 3, 1).AddDays(i) }));
        var fewNights = Enumerable.Range(1, 3).Select(i => new CheckIn { Date = Today.AddDays(-i), SleepHours = 7 }).ToList();

        var lines = YearReviews.Build(Inputs(habits: [walk, read], nights: fewNights)).Sections.Single().Lines;

        Assert.Equal(["Your steadiest habit was Walk, on 40 days; Read on 12."], lines);
    }

    private static StreamedTrack Streamed(int month, int day, int minute, string album, string artist, int? playId = null) => new()
    {
        PlayId = playId,
        PlayedAt = new DateTime(2026, month, day, 20, minute, 0, DateTimeKind.Utc), SpotifyTrackId = $"{album}-{minute}", TrackName = "t",
        AlbumName = album, SpotifyAlbumId = album, ArtistName = artist, DurationMs = 240_000, AlbumTrackCount = 8,
    };

    [Fact]
    public void Spotify_and_games_get_their_own_part_and_games_are_not_records()
    {
        // Two sittings of Kettle Pond (4 of 8 tracks each), one of Blue Hours; Kettle Pond is owned, so its listens logged plays.
        IReadOnlyList<StreamedTrack> streams =
        [
            .. Enumerable.Range(0, 4).Select(i => Streamed(3, 2, i * 4, "Kettle Pond", "Juniper Vale", playId: 1)),
            .. Enumerable.Range(0, 4).Select(i => Streamed(3, 9, i * 4, "Kettle Pond", "Juniper Vale", playId: 2)),
            .. Enumerable.Range(0, 4).Select(i => Streamed(4, 1, i * 4, "Blue Hours", "Ada Brightwater Quartet")),
        ];
        var plays = new[]
        {
            new YearPlay(new DateTime(2026, 3, 2, 20, 0, 0), "Kettle Pond", "Juniper Vale", PlaySource.Spotify),
            new YearPlay(new DateTime(2026, 3, 9, 20, 0, 0), "Kettle Pond", "Juniper Vale", PlaySource.Spotify),
            new YearPlay(new DateTime(2026, 1, 9, 20, 0, 0), "Kettle Pond", "Juniper Vale", PlaySource.Spotify),   // from before syncing: not a listen here
            new YearPlay(new DateTime(2026, 5, 1, 20, 0, 0), "Starfall Tactics", "Brightmoss", PlaySource.Manual, 90, MediaType.Game),
            new YearPlay(new DateTime(2026, 5, 2, 20, 0, 0), "Lighthouse Keeper", "Tidewater", PlaySource.Steam, 40, MediaType.Game),
        };
        var steam = new[] { new GameDay(1, "Lighthouse Keeper", new DateOnly(2026, 5, 2), 40), new GameDay(1, "Lighthouse Keeper", new DateOnly(2025, 12, 30), 500) };

        var r = YearReviews.Build(Inputs(plays: plays) with { Streams = streams, SteamDays = steam });

        var part = r.Sections.Single(s => s.Module == "Spotify & games");
        Assert.Equal("You streamed 48 minutes on Spotify since March, most of it Juniper Vale.", part.Lines[0]);
        Assert.Equal("Albums you played through most: Kettle Pond (twice) and Blue Hours (once).", part.Lines[1]);
        Assert.Equal("2 of those 3 album listens were records you own.", part.Lines[2]);
        // Steam's day counts once (not its play as well); last year's Steam day is left out.
        Assert.Equal("You played 2.2 hours of games, most of it Starfall Tactics (1.5 hours), then Lighthouse Keeper.", part.Lines[3]);
        Assert.Equal("You logged 3 plays across 1 record.", r.Sections.Single(s => s.Module == "MediaVault").Lines[0]);
    }
}
