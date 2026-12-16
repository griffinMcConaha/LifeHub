using System.Text.RegularExpressions;
using LifeHub.Core.Calendar;
using LifeHub.Core.Finance;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.Insights.Ask;

/// <summary>Answers about the collection, accounts, income, recurring charges and the calendar (decision 057).</summary>
public static partial class AskAnswers
{
    // ---------- money ----------

    public static AskAnswer Accounts(AskData data, string? name)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Finance is not { } s) return NoFinance();
        if (s.Accounts.Count == 0) return AskAnswer.Plain("There are no accounts on the budget sheet.", "/finance", "Finance dashboard");
        bool Says(FinanceAccount a, string word) => $"{a.Name} {a.AccountType}".Contains(word, StringComparison.OrdinalIgnoreCase);
        bool Group(FinanceAccount a, string group) => string.Equals(FinanceViews.GroupOf(a), group, StringComparison.OrdinalIgnoreCase);
        var exact = s.Accounts.Where(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        var picked = exact.Count > 0 ? exact : s.Accounts.Where(a => name switch
        {
            null => true,
            "debts" => a.Class == BalanceClass.Liability,
            "checking" => a.Class == BalanceClass.Asset && Says(a, "checking"),
            "savings" => a.Class == BalanceClass.Asset && (Says(a, "saving") || Says(a, "HYSA")),
            _ => Group(a, name),
        }).ToList();
        if (picked.Count == 0) return AskAnswer.Plain($"I don't see {name} on the Accounts tab of your budget sheet.", "/finance", "Finance dashboard");

        string AsOf(FinanceAccount a) => a.AsOf is { } d ? $", as of {d.ToString("MMM d", Us)}" : "";
        string Line(FinanceAccount a) => $"{a.Name}: {Money(a.Balance)}{(a.Class == BalanceClass.Liability ? " owed" : "")}{AsOf(a)}";
        if (picked.Count == 1)
        {
            var a = picked[0];
            return AskAnswer.Plain(a.Class == BalanceClass.Liability
                ? $"You owe {Money(a.Balance)} on {a.Name}{AsOf(a)}." : $"{a.Name} has {Money(a.Balance)}{AsOf(a)}.", "/finance", "Finance dashboard");
        }
        var have = picked.Where(a => a.Class == BalanceClass.Asset).Sum(a => a.Balance);
        var owe = picked.Where(a => a.Class == BalanceClass.Liability).Sum(a => a.Balance);
        var which = name is null or "debts" ? "" : $" in {name}";
        var across = $"across {Count(picked.Count, "account")}";
        var text = picked.TrueForAll(a => a.Class == BalanceClass.Asset) ? $"You have {Money(have)}{which}, {across}."
            : picked.TrueForAll(a => a.Class == BalanceClass.Liability) ? $"You owe {Money(owe)} {across}."
            : $"You have {Money(have)} and owe {Money(owe)}, {across}.";
        return new(text, [.. picked.OrderBy(a => a.Class).ThenByDescending(a => Math.Abs(a.Balance)).Take(MaxDetails).Select(Line)], "/finance", "Finance dashboard");
    }

    public static AskAnswer Income(AskData data, AskRange range)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(range);
        if (data.Finance is not { } s) return NoFinance();
        // Whole months follow the sheet's Spending Month, as the dashboard's "money in" does.
        var rows = s.Transactions.Where(t => string.Equals(t.Type, "Income", StringComparison.OrdinalIgnoreCase)
            && (range.IsWholeMonth ? (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == range.From : range.Contains(t.Date))).ToList();
        var href = "/finance/transactions" + Query(("month", range.IsWholeMonth ? range.From.ToString("yyyy-MM", Us) : null));
        if (rows.Count == 0) return AskAnswer.Plain($"No income recorded {Span(range)}.", href, "Transactions");
        var text = $"{Money(rows.Sum(t => t.Amount))} came in {Span(range)}, across {Count(rows.Count, "deposit")}."
            + (range.IsWholeMonth && range.Contains(data.Today) ? " The month isn't over yet." : "");
        return new(text, [.. rows.OrderByDescending(t => t.Date).Take(MaxDetails).Select(t => $"{t.Description}: {Money(t.Amount)} on {t.Date.ToString("MMM d", Us)}")], href, "Transactions");
    }

    public static AskAnswer Subscriptions(AskData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Finance is not { } s) return NoFinance();
        var active = s.RecurringCharges.Where(r => !string.Equals(r.Status, "Inactive", StringComparison.OrdinalIgnoreCase)).ToList();
        if (active.Count == 0) return AskAnswer.Plain("There are no recurring charges on your budget sheet.", "/finance/recurring", "Recurring and bills");
        var text = $"{Count(active.Count, "recurring charge")}, about {Money(FinanceViews.RecurringPerMonth(s))} a month in all.";
        var details = active.OrderByDescending(r => r.MonthlyEquivalent ?? r.Amount).Take(MaxDetails)
            .Select(r => $"{r.Name}: {Money(r.Amount)}{(r.Cadence is { } c ? " " + c.ToLowerInvariant() : "")}{(r.NextDate is { } d && d >= data.Today ? $", next {Day(d, data.Today)}" : "")}").ToList();
        return new(text, details, "/finance/recurring", "Recurring and bills");
    }

    // ---------- the calendar ----------

    public static AskAnswer Agenda(AskData data, AskRange range, string? name)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(range);
        // Part-way through a week or month, what's already gone by isn't what's being asked.
        var underway = range.Days > 1 && range.From < data.Today && range.To >= data.Today;
        var entries = (data.Agenda ?? []).Where(e => !e.Done && range.Contains(e.Date) && (!underway || e.Date >= data.Today)).ToList();
        string At(CalendarEntry e) => e.Start is { } t ? $" at {t.ToString("h:mm tt", Us)}" : "";
        string Kind(CalendarEntry e) => e.Kind switch
        {
            EntryKind.Bill => "Bill: ", EntryKind.TaskDue => "Due: ", EntryKind.Planned => "Planned: ", EntryKind.Goal => "Goal deadline: ", _ => "",
        };
        if (name is not null)
        {
            var words = Regex.Matches(name.ToLowerInvariant(), @"[\p{L}\d]+").Select(m => m.Value).ToList();
            var found = entries.Where(e => words.TrueForAll(w => e.Title.Contains(w.Length > 4 && w.EndsWith('s') ? w[..^1] : w, StringComparison.OrdinalIgnoreCase))).ToList();
            if (found.Count == 0) return AskAnswer.Plain($"Nothing called “{name}” is on your LifeHub calendar in the next 6 months.", "/calendar", "Calendar");
            return new($"{found[0].Title} is {DayAndDate(found[0].Date, data.Today)}{At(found[0])}.",
                [.. found.Skip(1).Take(MaxDetails).Select(e => $"{Kind(e)}{e.Title}: {DayAndDate(e.Date, data.Today)}{At(e)}")], "/calendar", "Calendar");
        }
        if (entries.Count == 0) return AskAnswer.Plain($"Nothing is on your LifeHub calendar {Span(range)}.", "/calendar", "Calendar");
        var text = $"{Count(entries.Count, "thing")}{(underway ? " left" : "")} on your calendar {Span(range)}.";
        if (range.Days > 1 && entries.Count > 2 && entries.GroupBy(e => e.Date).MaxBy(g => g.Count()) is { } busiest && busiest.Count() > 1)
            text += $" The fullest day is {DayAndDate(busiest.Key, data.Today).Replace("on ", "", StringComparison.Ordinal)}, with {busiest.Count()}.";
        var details = entries.Take(MaxDetails).Select(e => $"{Kind(e)}{e.Title}" + (range.Days > 1 ? $", {Day(e.Date, data.Today)}" : "") + At(e)).ToList();
        if (entries.Count > MaxDetails) details.Add($"and {entries.Count - MaxDetails} more");
        return new(text, details, "/calendar", "Calendar");
    }

    /// <summary>"tomorrow", or "on Thursday, Dec 17" when the day needs its date to be clear.</summary>
    private static string DayAndDate(DateOnly d, DateOnly today) =>
        Math.Abs(d.DayNumber - today.DayNumber) <= 1 ? Day(d, today) : "on " + d.ToString(d.Year == today.Year ? "dddd, MMM d" : "dddd, MMM d, yyyy", Us);

    // ---------- the collection ----------

    public static AskAnswer Collection(AskData data, AskRequest request)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);
        var all = data.Library ?? [];
        if (all.Count == 0) return AskAnswer.Plain("Your library is empty so far.", "/media", "Library");
        if (request.Fact == AskCollectionFact.Find) return Find(all, request.Name ?? "");

        // Formats are looked at pressing by pressing: an album owned on vinyl and CD is one of each.
        bool Fits(Release r) => r.Copies.Count > 0 && IsKind(r, request.Kind)
            && (request.Artist is null || r.ArtistDisplay.Contains(request.Artist, StringComparison.OrdinalIgnoreCase))
            && (request.Genre is null || r.Genres.Any(g => string.Equals(g.Genre?.Name, request.Genre, StringComparison.OrdinalIgnoreCase)));
        var items = all.Select(t => (Tile: t, Releases: t.Releases.Where(Fits).ToList())).Where(x => x.Releases.Count > 0).ToList();
        var releases = items.SelectMany(x => x.Releases).ToList();
        var copies = releases.SelectMany(r => r.Copies).ToList();
        string Named(string noun) => (request.Genre is null ? "" : request.Genre + " ") + noun + (request.Artist is null ? "" : $" by {request.Artist}");
        string Things(int n) => $"{n} {Named(n == 1 ? One(request.Kind) : Many(request.Kind))}";
        if (items.Count == 0) return AskAnswer.Plain($"You don't have any {Named(Many(request.Kind))} in your library.", "/media", "Library");
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), data.Zone));

        switch (request.Fact)
        {
            case AskCollectionFact.Value:
            case AskCollectionFact.MostValuable:
                return Value(copies, request.Fact == AskCollectionFact.MostValuable);

            case AskCollectionFact.NeedsGrading:
            {
                var ungraded = releases.SelectMany(r => r.Copies.Where(c => c.NeedsGrading).Select(c => (Release: r, c.AddedAt))).OrderByDescending(x => x.AddedAt).ToList();
                if (ungraded.Count == 0) return AskAnswer.Plain("Every copy has its grades.", "/media", "Library");
                return new($"{ungraded.Count} of {copies.Count} {(copies.Count == 1 ? "copy" : "copies")} still {(ungraded.Count == 1 ? "needs" : "need")} grading.",
                    [.. ungraded.Take(MaxDetails).Select(x => Label(x.Release))], "/media", "Library");
            }

            case AskCollectionFact.Newest:
            {
                var added = releases.SelectMany(r => r.Copies.Select(c => (Release: r, Day: Local(c.AddedAt), c.AddedAt)))
                    .Where(x => request.Range is null || request.Range.Contains(x.Day)).OrderByDescending(x => x.AddedAt).ToList();
                if (added.Count == 0) return AskAnswer.Plain($"You didn't add any {Named(Many(request.Kind))} {Span(request.Range!)}.", "/media", "Library");
                return new(request.Range is { } r ? $"You added {Things(added.Count)} {Span(r)}." : $"The newest is {Label(added[0].Release)}, added {Day(added[0].Day, data.Today)}.",
                    [.. added.Take(MaxDetails).Select(x => $"{Label(x.Release)}: added {Day(x.Day, data.Today)}")], "/media", "Library");
            }

            case AskCollectionFact.NotPlayed:
            {
                // Only music is logged as played. A play of any pressing counts for the album.
                var music = items.Where(x => x.Tile.Primary.MediaType == MediaType.Music).ToList();
                var silent = music.Where(x => !x.Tile.Releases.SelectMany(r => r.Plays).Any(p => request.Range is null || request.Range.Contains(Local(p.PlayedAt)))).ToList();
                var when = request.Range is { } r ? " " + Span(r) : "";
                if (silent.Count == 0) return AskAnswer.Plain($"Everything there has been played{when}.", "/media/played", "Played");
                return new($"{silent.Count} of {Things(music.Count)} {(silent.Count == 1 ? "has" : "have")} no plays logged{when}.",
                    [.. silent.OrderBy(x => x.Tile.LastAddedAt).Take(MaxDetails).Select(x => Label(x.Tile.Primary))], "/media", "Library");
            }

            default:
            {
                var text = $"You own {Things(items.Count)}" + (copies.Count > items.Count ? $", {copies.Count} copies in all." : ".");
                var narrowed = request.Artist is not null || request.Genre is not null;
                List<string> details = narrowed
                    ? [.. items.Select(x => x.Releases[0]).OrderBy(r => r.ArtistDisplay, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Year ?? int.MaxValue).Take(MaxDetails)
                        .Select(r => Label(r) + (r.Year is { } y ? $" ({y})" : ""))]
                    : [.. releases.GroupBy(FormatName).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(MaxDetails).Select(g => $"{g.Key}: {g.Count()}")];
                // "Vinyl: 12" under "You own 12 records" says nothing new.
                return new(text, !narrowed && details.Count < 2 ? [] : details, "/media", "Library");
            }
        }
    }

    private static AskAnswer Find(IReadOnlyList<LibraryTile> all, string name)
    {
        var releases = all.SelectMany(t => t.Releases.Select(r => (Tile: t, Release: r))).Where(x => x.Release.Copies.Count > 0).ToList();
        var found = releases.Where(x => string.Equals(x.Release.Title, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0 && name.Length >= 3)
            found = releases.Where(x => x.Release.Title.Contains(name, StringComparison.OrdinalIgnoreCase) || x.Release.ArtistDisplay.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) return AskAnswer.Plain($"No, I can't find “{name}” in your library.", "/media", "Library");
        string Line(Release r)
        {
            var shelf = r.Copies.Select(c => c.Shelf).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return $"{Label(r)}, {FormatName(r)}" + (r.Year is { } y ? $" ({y})" : "") + (r.Copies.Count > 1 ? $", {r.Copies.Count} copies" : "")
                + (shelf.Count > 0 ? $", on {string.Join(" and ", shelf)}" : "");
        }
        var one = found.Select(x => x.Tile.GroupKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;
        var href = one ? "/media/item/" + Uri.EscapeDataString(found[0].Tile.GroupKey) : "/media";
        return found.Count == 1
            ? AskAnswer.Plain($"Yes: {Line(found[0].Release)}.", href, "its page")
            : new($"Yes, {found.Count} matches.", [.. found.Take(MaxDetails).Select(x => Line(x.Release))], href, one ? "its page" : "Library");
    }

    private static AskAnswer Value(List<Copy> copies, bool top)
    {
        static string In(decimal amount, string? currency) => currency is null or "USD" ? Money(amount) : $"{amount.ToString("N2", Us)} {currency}";
        var v = CollectionValuation.Estimate(copies);
        string Between(decimal low, decimal high) => low == high ? In(low, v.Currency) : $"{In(low, v.Currency)} to {In(high, v.Currency)}";
        if (!v.HasAny)
            return AskAnswer.Plain("None of those copies can be valued yet: each one needs a grade and a Discogs price."
                + (v.Ungraded.HasAny ? $" For the {v.Ungraded.Count} ungraded with a listing, the cheapest listings add up to {In(v.Ungraded.Total, v.Ungraded.Currency)}." : ""),
                "/media/stats", "Stats");
        var best = v.TopValuable(MaxDetails).Select(x => $"{(x.Copy.Release is { } r ? Label(r) : "A copy")}: {Between(x.Low, x.High)}").ToList();
        var rest = v.NotValued.Count == 0 ? "" : $" {v.NotValued.Count} more {(v.NotValued.Count == 1 ? "isn't" : "aren't")} counted: no grade or no price.";
        return new(top
            ? $"Your most valuable is {best[0]}, by Discogs prices.{rest}"
            : $"Roughly {Between(v.Low, v.High)} for the {v.Valued.Count} graded {(v.Valued.Count == 1 ? "copy" : "copies")} with Discogs prices.{rest}",
            best, "/media/stats", "Stats");
    }

    private static bool IsKind(Release r, string? kind) => kind switch
    {
        "records" => r.MediaType == MediaType.Music && r.Format == ReleaseFormat.Vinyl,
        "CDs" => r.MediaType == MediaType.Music && r.Format == ReleaseFormat.CD,
        "cassettes" => r.MediaType == MediaType.Music && r.Format == ReleaseFormat.Cassette,
        "albums" => r.MediaType == MediaType.Music,
        "games" => r.MediaType == MediaType.Game,
        "books" => r.MediaType == MediaType.Book,
        "movies" => r.MediaType == MediaType.Movie,
        _ => true,
    };

    private static string Label(Release r) => r.Title + (string.IsNullOrWhiteSpace(r.ArtistDisplay) ? "" : " by " + r.ArtistDisplay);
    private static string Many(string? kind) => kind ?? "things";
    private static string One(string? kind) => kind is null ? "thing" : kind[..^1];

    private static string FormatName(Release r) => r.MediaType switch
    {
        MediaType.Game => "Game",
        MediaType.Book => "Book",
        MediaType.Movie => "Movie",
        _ => r.Format switch { ReleaseFormat.Vinyl => "Vinyl", ReleaseFormat.CD => "CD", ReleaseFormat.Cassette => "Cassette", _ => "Other music" },
    };
}
