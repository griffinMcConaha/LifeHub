using System.Globalization;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.Insights;

/// <summary>A play, flattened for the year: when, what it was, where it came from, and (games) how long.</summary>
public sealed record YearPlay(DateTime PlayedAtUtc, string Title, string Artist, PlaySource Source = PlaySource.Manual, int? Minutes = null, MediaType Kind = MediaType.Music);

/// <summary>A copy added to the library, flattened for the year.</summary>
public sealed record YearCopy(DateTime AddedAtUtc, string Title, string Artist, decimal? PricePaid);

/// <summary>Everything the review reads for one year. Finance is null when no budget sheet is connected.</summary>
public sealed record YearInputs(
    int Year,
    DateOnly Today,
    TimeZoneInfo Zone,
    IReadOnlyList<LifeTask> Tasks,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<Goal> Goals,
    IReadOnlyList<CheckIn> CheckIns,
    IReadOnlyList<YearPlay> Plays,
    IReadOnlyList<YearCopy> Copies,
    FinanceSnapshot? Finance,
    IReadOnlyList<StreamedTrack>? Streams = null,
    IReadOnlyList<GameDay>? SteamDays = null);

/// <summary>One month's counts. <see cref="Spent"/> is null when no spending was recorded that month (or Finance isn't connected).</summary>
public sealed record YearMonth(DateOnly Month, int TasksDone, int Plays, int RecordsAdded, decimal? Spent);

/// <summary>One module's year in a few plain sentences, with the page that has the rows.</summary>
public sealed record YearSection(string Module, IReadOnlyList<string> Lines, string Href, string LinkText);

public sealed record YearReview(int Year, bool SoFar, string Summary, IReadOnlyList<YearSection> Sections, IReadOnlyList<YearMonth> Months)
{
    public bool IsEmpty => Sections.Count == 0;
}

/// <summary>
/// A year in review across modules, worked out on every visit from stored rows (nothing about it is
/// saved). Every figure is a count or sum of the owner's own data; nothing is estimated.
/// </summary>
public static class YearReviews
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public static YearReview Build(YearInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var year = input.Year;
        var soFar = year == input.Today.Year;
        var first = new DateOnly(year, 1, 1);
        var last = soFar ? input.Today : new DateOnly(year, 12, 31);
        bool In(DateOnly d) => d >= first && d <= last;
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), input.Zone));

        var done = input.Tasks.Where(t => t.State == TaskState.Done && t.CompletedAt is { } c && In(Local(c))).ToList();
        var allPlays = input.Plays.Where(p => In(Local(p.PlayedAtUtc))).ToList();
        // Records only below: a Steam day or a game session isn't a record played.
        var plays = allPlays.Where(p => p.Kind == MediaType.Music).ToList();
        var copies = input.Copies.Where(c => In(Local(c.AddedAtUtc))).ToList();
        var nights = input.CheckIns.Where(c => In(c.Date) && c.SleepHours is not null).ToList();
        var spending = input.Finance?.Transactions.Where(t => In(t.Date) && t.NetSpending is > 0 or < 0).ToList();

        var sections = new List<YearSection>();

        // ---------- LifeOS ----------
        var life = new List<string>();
        if (done.Count > 0)
        {
            var busiest = done.GroupBy(t => Local(t.CompletedAt!.Value).Month).MaxBy(g => g.Count())!;
            life.Add($"You finished {Count(done.Count, "task")}, the most in {MonthName(busiest.Key)} ({busiest.Count()}).");
        }
        var habits = input.Habits.Select(h => (Habit: h, Days: h.Logs.Select(l => l.Date).Distinct().Count(In)))
            .Where(x => x.Days > 0).OrderByDescending(x => x.Days).ToList();
        if (habits.Count > 0)
        {
            var top = habits[0];
            life.Add(habits.Count == 1
                ? $"You kept up {top.Habit.Name} on {Count(top.Days, "day")}."
                : $"Your steadiest habit was {top.Habit.Name}, on {Count(top.Days, "day")}; {Join([.. habits.Skip(1).Take(3).Select(x => $"{x.Habit.Name} on {x.Days}")])}.");
        }
        var dated = input.Goals.Where(g => g.DueDate is { } d && In(d) || g.Cadence == GoalCadence.Yearly && year == input.Today.Year).ToList();
        if (dated.Count > 0)
        {
            var reached = dated.Count(g => LifeOsViews.Progress(g, last).Ratio >= 1);
            life.Add($"{reached} of {Count(dated.Count, "goal")} set for this year {(soFar ? "reached so far" : "reached")}.");
        }
        if (nights.Count >= 7)
            life.Add($"You logged {Count(nights.Count, "night")} of sleep, averaging {nights.Average(c => c.SleepHours!.Value).ToString("0.#", Us)} hours.");
        if (life.Count > 0) sections.Add(new("LifeOS", life, "/lifeos/review", "Weekly reviews"));

        // ---------- Finance ----------
        if (spending is { Count: > 0 })
        {
            var money = new List<string>();
            var total = spending.Sum(t => t.NetSpending!.Value);
            var cats = spending.GroupBy(t => t.Category ?? "Uncategorized").Select(g => (Name: g.Key, Sum: g.Sum(t => t.NetSpending!.Value)))
                .Where(x => x.Sum > 0).OrderByDescending(x => x.Sum).Take(3).ToList();
            money.Add($"You spent {Money(total)}{(cats.Count == 0 ? "" : $", most on {Join([.. cats.Select(c => $"{c.Name} ({Money(c.Sum)})")])}")}.");
            var months = spending.GroupBy(t => t.Date.Month).Select(g => (Month: g.Key, Sum: g.Sum(t => t.NetSpending!.Value))).ToList();
            // The current month is still in progress, and a month where refunds outweigh spending
            // is not a "low" month, so neither competes for highest or lowest.
            var complete = months.Where(m => !(soFar && m.Month == input.Today.Month) && m.Sum > 0).ToList();
            if (complete.Count >= 3)
            {
                var high = complete.MaxBy(m => m.Sum);
                var low = complete.MinBy(m => m.Sum);
                money.Add($"Highest spending: {MonthName(high.Month)} ({Money(high.Sum)}). Lowest: {MonthName(low.Month)} ({Money(low.Sum)}).");
            }
            foreach (var refundMonth in months.Where(m => m.Sum < 0).OrderBy(m => m.Month))
                money.Add($"In {MonthName(refundMonth.Month)}, refunds and reimbursements exceeded spending by {Money(-refundMonth.Sum)}.");
            var worth = input.Finance!.NetWorth.Where(n => n.Month.Year == year).OrderBy(n => n.Month).ToList();
            if (worth.Count >= 2)
            {
                var change = worth[^1].NetWorth - worth[0].NetWorth;
                money.Add($"Net worth went from {Money(worth[0].NetWorth)} in {MonthName(worth[0].Month.Month)} to {Money(worth[^1].NetWorth)} in {MonthName(worth[^1].Month.Month)}, {(change >= 0 ? "up" : "down")} {Money(Math.Abs(change))}.");
            }
            sections.Add(new("Finance", money, "/finance/transactions", "Transactions"));
        }

        // ---------- MediaVault ----------
        var media = new List<string>();
        if (copies.Count > 0)
        {
            var paid = copies.Where(c => c.PricePaid is not null).ToList();
            media.Add($"You added {Count(copies.Count, "record")} to the library" +
                (paid.Count == 0 ? "." : paid.Count == copies.Count ? $", {Money(paid.Sum(c => c.PricePaid!.Value))} paid in all." : $", {Money(paid.Sum(c => c.PricePaid!.Value))} paid for the {paid.Count} with a price noted."));
        }
        if (plays.Count > 0)
        {
            var record = plays.GroupBy(p => (p.Title, p.Artist)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Title, StringComparer.Ordinal).First();
            var artist = plays.GroupBy(p => p.Artist, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First();
            var records = plays.Select(p => (p.Title, p.Artist)).Distinct().Count();
            media.Add($"You logged {Count(plays.Count, "play")} across {Count(records, "record")}.");
            media.Add($"Most played: {record.Key.Title} by {record.Key.Artist} ({Times(record.Count())})" +
                (string.Equals(artist.Key, record.Key.Artist, StringComparison.OrdinalIgnoreCase) ? "." : $", and {artist.Key} was the artist you came back to most ({Times(artist.Count())})."));
        }
        if (media.Count > 0) sections.Add(new("MediaVault", media, "/media/played", "Played"));

        // ---------- Spotify & games ----------
        var streamed = new List<string>();
        var tracks = (input.Streams ?? []).Where(t => In(Local(t.PlayedAt))).ToList();
        if (tracks.Count > 0)
        {
            var hours = tracks.Sum(t => (long)t.DurationMs) / 3_600_000.0;
            var since = Local(tracks.Min(t => t.PlayedAt));
            var from = since > first.AddDays(14) ? $" since {MonthName(since.Month)}" : "";
            var artist = tracks.GroupBy(t => t.ArtistName, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Sum(t => (long)t.DurationMs)).ThenBy(g => g.Key, StringComparer.Ordinal).First();
            streamed.Add($"You streamed {Hours(hours)} on Spotify{from}, most of it {artist.Key}.");
            var listens = AlbumListens.Sittings(tracks).Where(l => l.IsListen).ToList();
            if (listens.Count > 0)
            {
                var albums = listens.GroupBy(l => l.AlbumKey).OrderByDescending(g => g.Count()).ThenBy(g => g.First().AlbumName, StringComparer.Ordinal)
                    .Take(3).Select(g => $"{StreamingMatch.CleanTitle(g.First().AlbumName)} ({Times(g.Count())})").ToList();
                streamed.Add($"Albums you played through most: {Join(albums)}.");
                // A listen of an owned album logged a play, and its tracks point at it (decision 041).
                var onShelf = Math.Min(listens.Count, tracks.Where(t => t.PlayId is not null).Select(t => t.PlayId).Distinct().Count());
                streamed.Add($"{onShelf} of those {Count(listens.Count, "album listen")} {(onShelf == 1 ? "was" : "were")} records you own.");
            }
        }
        var games = (input.SteamDays ?? []).Where(d => In(d.Date)).Select(d => (d.Name, d.Minutes))
            .Concat(allPlays.Where(p => p.Kind == MediaType.Game && p.Source != PlaySource.Steam && p.Minutes is not null).Select(p => (Name: p.Title, Minutes: p.Minutes!.Value)))
            .ToList();
        if (games.Count > 0)
        {
            var top = games.GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(g => (Name: g.Key, Minutes: g.Sum(x => x.Minutes)))
                .OrderByDescending(g => g.Minutes).ThenBy(g => g.Name, StringComparer.Ordinal).ToList();
            streamed.Add($"You played {Hours(games.Sum(g => g.Minutes) / 60.0)} of games, most of it {top[0].Name} ({Hours(top[0].Minutes / 60.0)})" +
                (top.Count > 1 ? $", then {Join([.. top.Skip(1).Take(2).Select(g => g.Name)])}." : "."));
        }
        if (streamed.Count > 0) sections.Add(new("Spotify & games", streamed, "/media/streaming", "Spotify & Steam"));

        // ---------- month by month ----------
        var monthRows = Enumerable.Range(1, last.Month).Select(m => new YearMonth(
            new DateOnly(year, m, 1),
            done.Count(t => Local(t.CompletedAt!.Value).Month == m),
            plays.Count(p => Local(p.PlayedAtUtc).Month == m),
            copies.Count(c => Local(c.AddedAtUtc).Month == m),
            spending?.Where(t => t.Date.Month == m).ToList() is { Count: > 0 } rows ? rows.Sum(t => t.NetSpending!.Value) : null)).ToList();

        var parts = new List<string>();
        if (done.Count > 0) parts.Add(Count(done.Count, "task") + " finished");
        if (plays.Count > 0) parts.Add(Count(plays.Count, "play"));
        if (copies.Count > 0) parts.Add(Count(copies.Count, "record") + " added");
        if (spending is { Count: > 0 }) parts.Add(Money(spending.Sum(t => t.NetSpending!.Value)) + " spent");
        var summary = parts.Count == 0
            ? $"Nothing logged in {year} yet."
            : Cap(Join(parts)) + ".";
        return new(year, soFar, summary, sections, monthRows);
    }

    public static string MonthName(int month) => new DateOnly(2000, month, 1).ToString("MMMM", Us);
    private static string Money(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(value).ToString("N0", Us);
    private static string Count(int n, string noun) => $"{n.ToString("N0", Us)} {noun}{(n == 1 ? "" : "s")}";
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Hours(double hours)
    {
        if (hours < 1) return Count(Math.Max(1, (int)Math.Round(hours * 60)), "minute");
        var text = hours.ToString(hours < 10 ? "0.#" : "N0", Us);
        return text == "1" ? "1 hour" : $"{text} hours";
    }
    private static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";
    private static string Join(List<string> parts) => parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];
}
