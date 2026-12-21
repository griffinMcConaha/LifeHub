using System.Globalization;
using LifeHub.Core.Common;

namespace LifeHub.Core.Cavs;

/// <summary>Where a plan game stands with the ticket exchange.</summary>
public enum ExchangeState
{
    /// <summary>Nothing to do: going, already swapped or passed on, or not in the plan.</summary>
    Settled,
    /// <summary>Not decided or can't make it, and the exchange is still open.</summary>
    Open,
    /// <summary>As <see cref="Open"/>, and the exchange closes within <see cref="CavsViews.NudgeWindow"/>.</summary>
    ClosingSoon,
    /// <summary>Not decided or can't make it, and the exchange has closed. Transfer or resale still works.</summary>
    Closed,
}

public sealed record GameView(CavsGame Game, DateTime TipOffLocal, DateTime ExchangeClosesLocal, ExchangeState Exchange)
{
    public bool NeedsYou => Exchange is ExchangeState.Open or ExchangeState.ClosingSoon or ExchangeState.Closed;
}

public sealed record EventView(CavsEvent Event, DateTime StartsLocal, DateTime? EndsLocal);

public sealed record CavsMonth(string Title, IReadOnlyList<GameView> Games);

public sealed record CavsSeason(int PlanGames, int Going, int Swapped, int PassedOn, int Undecided, int PlanGamesLeft);

/// <summary>The hub's page: the next game, what to decide, events and every upcoming home game by month.</summary>
public sealed record CavsHub(
    GameView? NextPlanGame,
    IReadOnlyList<GameView> ToDecide,
    IReadOnlyList<EventView> Events,
    IReadOnlyList<CavsMonth> Upcoming,
    CavsSeason Season,
    bool HasPlan);

/// <summary>
/// Rules for the Cavs hub. Nothing here is stored. Times come in as UTC and go out in the owner's zone.
/// </summary>
public static class CavsViews
{
    /// <summary>Plan games still to decide show in the bell this long before the exchange closes.</summary>
    public static readonly TimeSpan NudgeWindow = TimeSpan.FromDays(7);

    /// <summary>How long a game stays on the page after tip-off, so tonight's game doesn't vanish at 7:01.</summary>
    public static readonly TimeSpan StaysAfterTipOff = TimeSpan.FromHours(3);

    /// <summary>The exchange stops taking a game this many business hours before tip-off (decision 076).</summary>
    public const int ExchangeCutoffBusinessHours = 48;

    /// <summary>
    /// When the ticket exchange stops taking a game: 48 business hours before tip-off, counting only
    /// weekday hours, so a Monday 7 PM game closes the Thursday before at 7 PM. Holidays aren't known
    /// and aren't skipped, so the page calls it "about".
    /// </summary>
    public static DateTime ExchangeCloses(DateTime tipOffLocal)
    {
        var t = tipOffLocal;
        var left = ExchangeCutoffBusinessHours;
        while (left > 0)
        {
            t = t.AddHours(-1);
            if (t.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) left--;
        }
        return t;
    }

    public static ExchangeState Exchange(CavsGame game, DateTime closesLocal, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (!game.InPlan || game.Plan is GamePlan.Going or GamePlan.Swapped or GamePlan.PassedOn) return ExchangeState.Settled;
        if (nowLocal >= closesLocal) return ExchangeState.Closed;
        return closesLocal - nowLocal <= NudgeWindow ? ExchangeState.ClosingSoon : ExchangeState.Open;
    }

    public static GameView View(CavsGame game, DateTime nowLocal, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(game);
        var tip = ToLocal(game.TipOffUtc, zone);
        var closes = ExchangeCloses(tip);
        return new GameView(game, tip, closes, Exchange(game, closes, nowLocal));
    }

    public static CavsHub Build(IEnumerable<CavsGame> games, IEnumerable<CavsEvent> events, DateTime nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(zone);
        var nowLocal = ToLocal(nowUtc, zone);
        var all = games.Where(g => g.GoneFromScheduleAt is null).OrderBy(g => g.TipOffUtc).ToList();
        var upcoming = all.Where(g => g.TipOffUtc + StaysAfterTipOff > nowUtc).Select(g => View(g, nowLocal, zone)).ToList();

        var plan = all.Where(g => g.InPlan).ToList();
        var season = new CavsSeason(
            plan.Count,
            plan.Count(g => g.Plan == GamePlan.Going),
            plan.Count(g => g.Plan == GamePlan.Swapped),
            plan.Count(g => g.Plan == GamePlan.PassedOn),
            plan.Count(g => g.Plan is GamePlan.NotSure or GamePlan.CantMake && g.TipOffUtc > nowUtc),
            plan.Count(g => g.TipOffUtc + StaysAfterTipOff > nowUtc));

        var months = upcoming
            .GroupBy(v => new DateOnly(v.TipOffLocal.Year, v.TipOffLocal.Month, 1))
            .Select(m => new CavsMonth(m.Key.ToString("MMMM yyyy", CultureInfo.InvariantCulture), [.. m]))
            .ToList();

        var toDecide = upcoming.Where(v => v.NeedsYou && v.TipOffLocal > nowLocal)
            .OrderBy(v => v.Exchange == ExchangeState.Closed ? 1 : 0).ThenBy(v => v.ExchangeClosesLocal)
            .ToList();

        var eventViews = events
            .Where(e => (e.EndsUtc ?? e.StartsUtc + StaysAfterTipOff) > nowUtc)
            .OrderBy(e => e.StartsUtc)
            .Select(e => new EventView(e, ToLocal(e.StartsUtc, zone), e.EndsUtc is { } end ? ToLocal(end, zone) : null))
            .ToList();

        return new CavsHub(
            upcoming.FirstOrDefault(v => v.Game.InPlan && v.Game.Plan is not (GamePlan.Swapped or GamePlan.PassedOn)),
            toDecide, eventViews, months, season, plan.Count > 0);
    }

    /// <summary>"Cavs vs Knicks".</summary>
    public static string Matchup(CavsGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return "Cavs vs " + game.Opponent;
    }

    /// <summary>"Mon Dec 21 at 7:00 PM", or "Mon Dec 21, time to be set".</summary>
    public static string When(DateTime local, bool timeTbd) =>
        local.ToString("ddd MMM d", CultureInfo.InvariantCulture) + (timeTbd ? ", time to be set" : " at " + Clocks.Time(local));

    /// <summary>
    /// When the exchange closes, in words. A close at midnight reads as the end of the day before
    /// ("the end of Wed Jan 6"), not as "Thu at 12:00 AM", which people read as Thursday night.
    /// </summary>
    public static string Closes(DateTime closesLocal) =>
        closesLocal.TimeOfDay == TimeSpan.Zero
            ? "the end of " + closesLocal.AddDays(-1).ToString("ddd MMM d", CultureInfo.InvariantCulture)
            : When(closesLocal, timeTbd: false);

    public static string PlanLabel(GamePlan plan) => plan switch
    {
        GamePlan.NotSure => "Not sure yet",
        GamePlan.Going => "Going",
        GamePlan.CantMake => "Can't make it",
        GamePlan.Swapped => "Swapped",
        GamePlan.PassedOn => "Passed on",
        _ => plan.ToString(),
    };

    /// <summary>One line on where a plan game stands with the exchange.</summary>
    public static string ExchangeLine(GameView v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var closes = Closes(v.ExchangeClosesLocal);
        return v.Exchange switch
        {
            ExchangeState.Open or ExchangeState.ClosingSoon => "The exchange takes it until about " + closes + ".",
            ExchangeState.Closed => "The exchange has closed for this game. You can still transfer or sell the tickets in SeatGeek.",
            _ => "",
        };
    }

    /// <summary>The page link, which the reminder and the bell open.</summary>
    public const string PageHref = "/cavs";

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // A time skipped by the spring clock change is moved an hour on rather than refused.
        if (zone.IsInvalidTime(unspecified)) unspecified = unspecified.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, zone);
    }
}
