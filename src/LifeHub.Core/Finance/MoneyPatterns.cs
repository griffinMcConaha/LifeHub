using System.Globalization;
using System.Text;

namespace LifeHub.Core.Finance;

public enum Cadence { Weekly, Biweekly, Monthly }

/// <summary>A charge that repeats on a steady schedule at a steady amount, found in the transactions.</summary>
public sealed record RepeatingCharge(
    string Name,
    string Key,
    string? Category,
    string? Account,
    Cadence Cadence,
    decimal Amount,
    decimal? PreviousAmount,
    DateOnly LastDate,
    DateOnly NextExpected,
    int Count,
    string? TrackedAs)
{
    public decimal YearlyCost => Amount * Cadence switch { Cadence.Weekly => 52, Cadence.Biweekly => 26, _ => 12 };

    /// <summary>The latest charge differs from the one before (a price change).</summary>
    public bool PriceChanged => PreviousAmount is not null;

    /// <summary>Not on the sheet's recurring table or bill calendar.</summary>
    public bool Untracked => TrackedAs is null;
}

public enum UnusualKind { AboveUsualHere, FirstTimeHere, AboveUsualCategory }

public sealed record UnusualCharge(FinanceTransaction Transaction, UnusualKind Kind, decimal? Usual, string Reason);

public enum CashFlowSource { Income, Bill, Recurring, Repeating }

public sealed record CashFlowEvent(DateOnly Date, string Name, decimal Amount, CashFlowSource Source, decimal BalanceAfter);

/// <summary>
/// Checking balance over the next weeks: today's balance, plus pay that arrives on a steady
/// schedule, minus unpaid bills, the sheet's recurring charges and repeating checking payments.
/// Card purchases count only when the card is paid, which this can't date, so the card balance is
/// reported beside the forecast instead of guessed into it.
/// </summary>
public sealed record CashFlowForecast(
    bool HasChecking,
    IReadOnlyList<string> Accounts,
    decimal Start,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashFlowEvent> Events,
    decimal End,
    decimal Lowest,
    DateOnly LowestOn,
    decimal CardBalance,
    int BillsWithoutAmount)
{
    public bool GoesNegative => Lowest < 0;

    public bool GetsThin => Lowest < MoneyPatterns.Cushion;
}

public sealed record CategoryPace(string Category, decimal ThisMonth, decimal Usual, FinanceTransaction? Biggest)
{
    public decimal Difference => ThisMonth - Usual;
}

public sealed record SavingsRate(DateOnly Month, decimal MoneyIn, decimal Spent)
{
    public decimal Rate => MoneyIn <= 0 ? 0 : (MoneyIn - Spent) / MoneyIn;
}

/// <summary>This month so far against the same point in the months before.</summary>
public sealed record SpendingComparison(
    DateOnly Month,
    int Day,
    decimal ThisMonth,
    decimal Usual,
    int MonthsCompared,
    IReadOnlyList<CategoryPace> Categories,
    IReadOnlyList<SavingsRate> SavingsRates)
{
    public decimal Difference => ThisMonth - Usual;

    public decimal? AverageSavingsRate => SavingsRates.Count == 0 ? null : SavingsRates.Average(r => r.Rate);
}

/// <summary>
/// Patterns found in the budget sheet's transactions: repeating charges, unusual charges, a
/// cash-flow forecast and spending against your own usual. All worked out when shown, from the
/// snapshot in memory; nothing is stored and nothing leaves the server.
/// </summary>
public static class MoneyPatterns
{
    /// <summary>A checking balance under this is called "thin" in the forecast.</summary>
    public const decimal Cushion = 500m;

    public const int UnusualWindowDays = 45;

    private static readonly CultureInfo Us = CultureInfo.InvariantCulture;

    // ---- Merchants ------------------------------------------------------------------------

    /// <summary>"SUNOCO 0412 FUEL" → "SUNOCO FUEL", "GREEN GROCER #12" → "GREEN GROCER": store numbers and punctuation dropped, two words kept.</summary>
    public static string MerchantKey(string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        var sb = new StringBuilder();
        foreach (var ch in description.ToUpperInvariant()) sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Any(char.IsDigit)).Take(2).ToList();
        return words.Count == 0 ? description.Trim().ToUpperInvariant() : string.Join(' ', words);
    }

    /// <summary>Weekly, every two weeks or monthly, when at least three dates are evenly spaced.</summary>
    public static Cadence? CadenceOf(IReadOnlyList<DateOnly> dates)
    {
        ArgumentNullException.ThrowIfNull(dates);
        if (dates.Count < 3) return null;
        var sorted = dates.OrderBy(d => d).ToList();
        var gaps = sorted.Zip(sorted.Skip(1), (a, b) => b.DayNumber - a.DayNumber).ToList();
        if (gaps.All(g => g is >= 6 and <= 8)) return Cadence.Weekly;
        if (gaps.All(g => g is >= 13 and <= 15)) return Cadence.Biweekly;
        if (gaps.All(g => g is >= 27 and <= 33)) return Cadence.Monthly;
        return null;
    }

    public static DateOnly Next(DateOnly from, Cadence cadence) => cadence switch
    {
        Cadence.Weekly => from.AddDays(7),
        Cadence.Biweekly => from.AddDays(14),
        _ => from.AddMonths(1),
    };

    private static int PeriodDays(Cadence c) => c switch { Cadence.Weekly => 7, Cadence.Biweekly => 14, _ => 31 };

    private static bool IsExpense(FinanceTransaction t) => string.Equals(t.Type, "Expense", StringComparison.OrdinalIgnoreCase);

    private static decimal Median(IEnumerable<decimal> values)
    {
        var v = values.OrderBy(x => x).ToList();
        if (v.Count == 0) return 0;
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
    }

    /// <summary>The sheet's name for a charge (recurring table or bill calendar) that shares a word of four or more letters with it.</summary>
    public static string? TrackedName(FinanceSnapshot snapshot, string merchantKey, string? account = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var words = merchantKey.Split(' ').Where(w => w.Length >= 4).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return snapshot.RecurringCharges.Where(r => !string.Equals(r.Status, "Inactive", StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(r.Account) || string.Equals(r.Account.Trim(), account?.Trim(), StringComparison.OrdinalIgnoreCase))).Select(r => r.Name)
            .Concat(snapshot.Bills.Where(b => !string.Equals(b.Status, "Inactive", StringComparison.OrdinalIgnoreCase)).Select(b => b.Name))
            .FirstOrDefault(name => MerchantKey(name).Split(' ').Any(words.Contains)
                || string.Equals(MerchantKey(name), merchantKey, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Repeating charges ----------------------------------------------------------------

    /// <summary>
    /// Charges with at least three evenly spaced payments to one merchant at a steady amount (each
    /// within 15% of the usual, the latest allowed to differ, which reads as a price change), still
    /// active (the last one no more than one and a half periods ago).
    /// </summary>
    public static IReadOnlyList<RepeatingCharge> RepeatingCharges(FinanceSnapshot snapshot, DateOnly today, bool includeTransfers = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var found = new List<RepeatingCharge>();
        // With transfers, every typed row that isn't money in: savings moves and card payments leave checking too.
        var rows = snapshot.Transactions.Where(t => !t.IsIncome && (IsExpense(t) || (includeTransfers && t.Type is not null)));
        foreach (var g in rows.GroupBy(t => (Key: MerchantKey(t.Description), Account: t.Account ?? "")))
        {
            var list = g.OrderBy(t => t.Date).ThenBy(t => t.SheetRow).ToList();
            var cadence = CadenceOf(list.Select(t => t.Date).ToList());
            if (cadence is null) continue;
            var last = list[^1];
            if (today.DayNumber - last.Date.DayNumber > PeriodDays(cadence.Value) * 1.5) continue;

            var earlier = list.Take(list.Count - 1).Select(t => t.Amount).ToList();
            var usual = Median(earlier);
            if (usual <= 0 || earlier.Any(a => Math.Abs(a - usual) > usual * 0.15m)) continue;
            if (Math.Abs(last.Amount - usual) > usual * 0.5m) continue;
            var previous = list[^2].Amount;
            decimal? changed = Math.Abs(last.Amount - previous) >= 0.5m && Math.Abs(last.Amount - previous) >= previous * 0.01m ? previous : null;

            found.Add(new RepeatingCharge(
                last.Description, g.Key.Key, last.Category, last.Account, cadence.Value, last.Amount, changed,
                last.Date, Next(last.Date, cadence.Value), list.Count, TrackedName(snapshot, g.Key.Key, last.Account)));
        }
        // A merchant word alone cannot identify a product/account. An unscoped sheet row can
        // suppress only one exact-name, amount and cadence candidate; ambiguous rows stay visible.
        bool Fits(RecurringCharge row, RepeatingCharge candidate) =>
            string.Equals(MerchantKey(row.Name), candidate.Key, StringComparison.OrdinalIgnoreCase)
            && row.Amount == candidate.Amount
            && CadenceFor(row.Cadence) == candidate.Cadence
            && (string.IsNullOrWhiteSpace(row.Account) || string.Equals(row.Account.Trim(), candidate.Account?.Trim(), StringComparison.OrdinalIgnoreCase));
        bool Stopped(RepeatingCharge candidate) => snapshot.RecurringCharges.Any(row =>
            string.Equals(row.Status, "Inactive", StringComparison.OrdinalIgnoreCase) && Fits(row, candidate)
            && found.Count(c => Fits(row, c)) == 1
            && !snapshot.RecurringCharges.Any(active => !string.Equals(active.Status, "Inactive", StringComparison.OrdinalIgnoreCase)
                && Fits(active, candidate)));
        return found.Where(c => !Stopped(c)).OrderByDescending(c => c.YearlyCost).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---- Unusual charges ------------------------------------------------------------------

    /// <summary>
    /// Expenses in the last <paramref name="days"/> days that stand out against your own history,
    /// checked in this order: at least twice (and $20 over) the usual at a merchant you've paid three
    /// or more times; three times (and $30 over) the usual in a category with five or more earlier
    /// charges; or a first charge of $50 or more from a merchant (when the sheet covers at least 60
    /// days before it).
    /// </summary>
    public static IReadOnlyList<UnusualCharge> UnusualCharges(FinanceSnapshot snapshot, DateOnly today, int days = UnusualWindowDays)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var expenses = snapshot.Transactions.Where(IsExpense).ToList();
        if (expenses.Count == 0) return [];
        var earliest = snapshot.Transactions.Min(t => t.Date);
        var result = new List<UnusualCharge>();
        foreach (var t in expenses.Where(t => t.Date > today.AddDays(-days) && t.Date <= today).OrderByDescending(t => t.Date).ThenByDescending(t => t.SheetRow))
        {
            var key = MerchantKey(t.Description);
            var before = expenses.Where(x => x.Date < t.Date || (x.Date == t.Date && x.SheetRow < t.SheetRow)).ToList();
            var here = before.Where(x => MerchantKey(x.Description) == key).Select(x => x.Amount).ToList();
            if (here.Count >= 3)
            {
                var usual = Median(here);
                if (t.Amount >= usual * 2 && t.Amount - usual >= 20)
                    result.Add(new UnusualCharge(t, UnusualKind.AboveUsualHere, usual,
                        $"About {Times(t.Amount / usual)} what you usually pay here ({Money(usual)})"));
                continue;
            }
            // Against the category first: "three times your usual dining out" says more than "a new merchant".
            if (t.Category is { } category && !t.NeedsCategory)
            {
                var inCategory = before.Where(x => string.Equals(x.Category, category, StringComparison.OrdinalIgnoreCase)).Select(x => x.Amount).ToList();
                var usual = Median(inCategory);
                if (inCategory.Count >= 5 && t.Amount >= usual * 3 && t.Amount - usual >= 30)
                {
                    result.Add(new UnusualCharge(t, UnusualKind.AboveUsualCategory, usual,
                        $"About {Times(t.Amount / usual)} your usual {category.ToLower(Us)} charge ({Money(usual)})"));
                    continue;
                }
            }
            if (here.Count == 0 && t.Amount >= 50 && t.Date.DayNumber - earliest.DayNumber >= 60)
            {
                result.Add(new UnusualCharge(t, UnusualKind.FirstTimeHere, null, "The first charge from this merchant in your sheet"));
            }
        }
        return result;
    }

    private static string Times(decimal ratio)
    {
        var r = Math.Round(ratio, 0, MidpointRounding.AwayFromZero);
        return r <= 2 ? "twice" : $"{r.ToString("0", Us)} times";
    }

    private static string Money(decimal v) => "$" + v.ToString("N2", Us);

    // ---- Cash flow ------------------------------------------------------------------------

    public static CashFlowForecast Forecast(FinanceSnapshot snapshot, DateOnly today, int days = 30)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var to = today.AddDays(days);
        var checking = snapshot.Accounts
            .Where(a => a.Class == BalanceClass.Asset && string.Equals(a.AccountType, "Checking", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var names = checking.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var card = snapshot.Accounts
            .Where(a => a.Class == BalanceClass.Liability && string.Equals(a.AccountType, "Credit card", StringComparison.OrdinalIgnoreCase))
            .Sum(a => a.Balance);
        var start = checking.Sum(a => a.Balance);
        var events = new List<(DateOnly Date, string Name, decimal Amount, CashFlowSource Source)>();

        // Pay that arrives into checking on a steady schedule.
        foreach (var g in snapshot.Transactions
                     .Where(t => string.Equals(t.Type, "Income", StringComparison.OrdinalIgnoreCase) && t.Account is not null && names.Contains(t.Account))
                     .GroupBy(t => MerchantKey(t.Description)))
        {
            var list = g.OrderBy(t => t.Date).ToList();
            if (CadenceOf(list.Select(t => t.Date).ToList()) is not { } cadence) continue;
            if (today.DayNumber - list[^1].Date.DayNumber > PeriodDays(cadence) * 1.5) continue;
            var amount = Median(list.TakeLast(3).Select(t => t.Amount));
            for (var d = Next(list[^1].Date, cadence); d <= to; d = Next(d, cadence))
                if (d > today) events.Add((d, list[^1].Description, amount, CashFlowSource.Income));
        }

        // Unpaid bills from the bill calendar (late ones count today).
        var billsWithoutAmount = 0;
        foreach (var b in snapshot.Bills.Where(b => !b.Paid && b.DueDate is { } d && d <= to
                     && !string.Equals(b.Status, "Inactive", StringComparison.OrdinalIgnoreCase)))
        {
            if (b.Amount is not { } amount) { billsWithoutAmount++; continue; }
            var due = b.DueDate!.Value < today ? today : b.DueDate.Value;
            events.Add((due, b.Name, -amount, CashFlowSource.Bill));
        }

        // Charges seen repeating in the transactions: those on a card are paid with the card bill, not from checking.
        var repeating = RepeatingCharges(snapshot, today, includeTransfers: true);
        bool OnCard(string name) => repeating.Any(r => !names.Contains(r.Account ?? "") && SameCharge(r.Key, MerchantKey(name)));
        // A bill covers one occurrence, not every future month in a longer forecast.
        // Include paid bills too: an occurrence already paid must not be projected again.
        bool CoveredByBill(string key, DateOnly date, Cadence? cadence) => snapshot.Bills.Any(b =>
            b.DueDate is { } due
            && SameCharge(MerchantKey(b.Name), key)
            && (cadence == Cadence.Monthly ? due.Year == date.Year && due.Month == date.Month : Math.Abs(due.DayNumber - date.DayNumber) <= 3));

        // The sheet's recurring table, for charges the bill calendar doesn't already cover.
        var recurringKeys = new List<string>();
        foreach (var r in snapshot.RecurringCharges.Where(r => !string.Equals(r.Status, "Inactive", StringComparison.OrdinalIgnoreCase) && r.NextDate is not null))
        {
            var key = MerchantKey(r.Name);
            recurringKeys.Add(key);
            if (OnCard(r.Name)) continue;
            var cadence = r.Cadence?.ToUpperInvariant() switch
            {
                "WEEKLY" => Cadence.Weekly,
                "BIWEEKLY" or "EVERY 2 WEEKS" => Cadence.Biweekly,
                "MONTHLY" => (Cadence?)Cadence.Monthly,
                _ => null,
            };
            for (var d = r.NextDate!.Value; d <= to; d = cadence is { } c ? Next(d, c) : to.AddDays(1))
                if (d > today && !CoveredByBill(key, d, cadence)) events.Add((d, r.Name, -r.Amount, CashFlowSource.Recurring));
        }

        // Repeating payments out of checking that neither table covers.
        foreach (var r in repeating.Where(r => names.Contains(r.Account ?? "") && !recurringKeys.Any(k => SameCharge(k, r.Key))))
        {
            for (var d = r.NextExpected; d <= to; d = Next(d, r.Cadence))
                if (d > today && !CoveredByBill(r.Key, d, r.Cadence)) events.Add((d, r.Name, -r.Amount, CashFlowSource.Repeating));
        }

        var running = start;
        var lowest = start;
        var lowestOn = today;
        var ordered = new List<CashFlowEvent>();
        // Money in before money out on the same day, so a payday doesn't look like a dip.
        foreach (var e in events.OrderBy(e => e.Date).ThenByDescending(e => e.Amount))
        {
            running += e.Amount;
            ordered.Add(new CashFlowEvent(e.Date, e.Name, e.Amount, e.Source, running));
            if (running < lowest) { lowest = running; lowestOn = e.Date; }
        }
        return new CashFlowForecast(checking.Count > 0, checking.Select(a => a.Name).ToList(), start, today, to, ordered, running, lowest, lowestOn, card, billsWithoutAmount);
    }

    private static Cadence? CadenceFor(string? cadence) => cadence?.Trim().ToUpperInvariant() switch
    {
        "WEEKLY" => Cadence.Weekly,
        "BIWEEKLY" or "EVERY 2 WEEKS" => Cadence.Biweekly,
        "MONTHLY" => Cadence.Monthly,
        _ => null,
    };

    private static bool SameCharge(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        || a.Split(' ').Where(w => w.Length >= 4).Intersect(b.Split(' ').Where(w => w.Length >= 4), StringComparer.OrdinalIgnoreCase).Any();

    // ---- Spending against usual -----------------------------------------------------------

    /// <summary>
    /// Spending so far this month against the average of up to three earlier months at the same
    /// day of the month (the 9th against each month's first nine days), by category, plus the
    /// savings rate of each of the last three full months that had money in.
    /// </summary>
    public static SpendingComparison SpendingVsUsual(FinanceSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var month = new DateOnly(today.Year, today.Month, 1);
        var spending = snapshot.Transactions.Where(t => t.NetSpending is > 0 or < 0).ToList();
        DateOnly MonthOf(FinanceTransaction t) => t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1);

        List<FinanceTransaction> ToDay(DateOnly m)
        {
            var cutoff = Math.Min(today.Day, DateTime.DaysInMonth(m.Year, m.Month));
            return spending.Where(t => MonthOf(t) == m && (t.Date.Year != m.Year || t.Date.Month != m.Month || t.Date.Day <= cutoff)).ToList();
        }

        var current = spending.Where(t => MonthOf(t) == month && t.Date <= today).ToList();
        // Only months the sheet covers from (nearly) their first day, so a half-recorded month doesn't drag the average down.
        var earliest = snapshot.Transactions.Count == 0 ? DateOnly.MaxValue : snapshot.Transactions.Min(t => t.Date);
        var earlier = Enumerable.Range(1, 3).Select(i => month.AddMonths(-i))
            .Where(m => earliest <= m.AddDays(6))
            .Select(ToDay)
            .ToList();

        static string Cat(FinanceTransaction t) => t.NeedsCategory ? "Uncategorized" : t.Category!;
        var categories = current.Select(Cat).Concat(earlier.SelectMany(m => m.Select(Cat))).Distinct(StringComparer.OrdinalIgnoreCase);
        var paces = categories
            .Select(c =>
            {
                var now = current.Where(t => string.Equals(Cat(t), c, StringComparison.OrdinalIgnoreCase)).ToList();
                var usual = earlier.Count == 0 ? 0 : earlier.Average(m => m.Where(t => string.Equals(Cat(t), c, StringComparison.OrdinalIgnoreCase)).Sum(t => t.NetSpending!.Value));
                return new CategoryPace(c, now.Sum(t => t.NetSpending!.Value), Math.Round(usual, 2), now.OrderByDescending(t => t.NetSpending).FirstOrDefault());
            })
            .Where(p => p.ThisMonth != 0 || p.Usual != 0)
            .OrderByDescending(p => Math.Abs(p.Difference)).ThenBy(p => p.Category, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rates = Enumerable.Range(1, 3)
            .Select(i => FinanceViews.Month(snapshot, month.AddMonths(-i)))
            .Where(s => s.MoneyIn > 0)
            .Select(s => new SavingsRate(s.Month, s.MoneyIn, s.Spent))
            .ToList();

        return new SpendingComparison(
            month, today.Day,
            current.Sum(t => t.NetSpending!.Value),
            earlier.Count == 0 ? 0 : Math.Round(earlier.Average(m => m.Sum(t => t.NetSpending!.Value)), 2),
            earlier.Count, paces, rates);
    }
}
