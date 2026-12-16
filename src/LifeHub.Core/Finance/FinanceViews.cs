namespace LifeHub.Core.Finance;

public sealed record SpendingLine(string Name, decimal Amount);

public sealed record MonthSummary(DateOnly Month, decimal Spent, decimal MoneyIn, IReadOnlyList<SpendingLine> BySection, IReadOnlyList<SpendingLine> ByCategory, int TransactionCount);

public sealed record NetWorthView(decimal Assets, decimal Liabilities, decimal NetWorth, decimal? ChangeSinceLastSnapshot, DateOnly? LastSnapshotMonth);

/// <summary>A suggested category for a transaction, from the sheet's own Categorization Rules.</summary>
public sealed record CategorySuggestion(string Category, string? NeedWant, string? Confidence, string RulePattern);

/// <summary>Accounts of one kind (cash, investing, cards, loans) with their total; debts are positive amounts owed.</summary>
public sealed record AccountGroup(string Name, bool Owed, decimal Total, IReadOnlyList<FinanceAccount> Accounts);

public sealed record ReviewCandidate(FinanceTransaction Transaction, CategorySuggestion? Suggestion);

public sealed record TransactionFilter(string? Query = null, string? Category = null, string? Account = null, DateOnly? Month = null, bool OnlyNeedsCategory = false);

/// <summary>
/// Everything LifeHub shows about money is worked out here from a <see cref="FinanceSnapshot"/>,
/// when it is shown. Nothing is stored (derived values are never stored).
/// </summary>
public static class FinanceViews
{
    private static readonly string[] CashTypes = ["Checking", "Savings", "HYSA", "Cash wallet"];

    public static MonthSummary Month(FinanceSnapshot snapshot, DateOnly month)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var first = new DateOnly(month.Year, month.Month, 1);
        var inMonth = snapshot.Transactions.Where(t => (t.SpendingMonth ?? new DateOnly(t.Date.Year, t.Date.Month, 1)) == first).ToList();
        var spending = inMonth.Where(t => t.NetSpending is > 0 or < 0).ToList();
        var spent = spending.Sum(t => t.NetSpending!.Value);
        var moneyIn = inMonth.Where(t => string.Equals(t.Type, "Income", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Amount);
        var bySection = spending.GroupBy(t => t.BudgetSection ?? "Uncategorized")
            .Select(g => new SpendingLine(g.Key, g.Sum(t => t.NetSpending!.Value)))
            .OrderByDescending(l => l.Amount).ToList();
        var byCategory = spending.GroupBy(t => t.Category ?? "Uncategorized")
            .Select(g => new SpendingLine(g.Key, g.Sum(t => t.NetSpending!.Value)))
            .OrderByDescending(l => l.Amount).ToList();
        return new MonthSummary(first, spent, moneyIn, bySection, byCategory, inMonth.Count);
    }

    /// <summary>Net worth from today's account balances, compared with the last month-end snapshot.</summary>
    public static NetWorthView NetWorth(FinanceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var assets = snapshot.Accounts.Where(a => a.Class == BalanceClass.Asset).Sum(a => a.Balance);
        var liabilities = snapshot.Accounts.Where(a => a.Class == BalanceClass.Liability).Sum(a => a.Balance);
        var net = assets - liabilities;
        var last = snapshot.NetWorth.LastOrDefault();
        return new NetWorthView(assets, liabilities, net, last is null ? null : net - last.NetWorth, last?.Month);
    }

    public static decimal CashOnHand(FinanceSnapshot snapshot) =>
        snapshot.Accounts.Where(a => a.Class == BalanceClass.Asset && CashTypes.Contains(a.AccountType ?? "", StringComparer.OrdinalIgnoreCase)).Sum(a => a.Balance);

    /// <summary>Unpaid bills due from today through <paramref name="days"/> days ahead, plus any past due, in date order.</summary>
    public static IReadOnlyList<UpcomingBill> BillsDue(FinanceSnapshot snapshot, DateOnly today, int days = 30) =>
        snapshot.Bills
            .Where(b => !b.Paid && b.DueDate is { } d && d <= today.AddDays(days)
                && !string.Equals(b.Status, "Inactive", StringComparison.OrdinalIgnoreCase))
            .OrderBy(b => b.DueDate)
            .ToList();

    public static IReadOnlyList<ReviewItem> OpenReviewItems(FinanceSnapshot snapshot) =>
        snapshot.ReviewItems.Where(i => !string.Equals(i.Status, "Resolved", StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Transactions waiting for a category, newest first, each with the sheet's own rule suggestion if one matches.</summary>
    public static IReadOnlyList<ReviewCandidate> ToCategorize(FinanceSnapshot snapshot, int max = 25) =>
        snapshot.Transactions.Where(t => t.NeedsCategory)
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.SheetRow)
            .Take(max)
            .Select(t => new ReviewCandidate(t, Suggest(snapshot.Rules, t.Description) ?? FromHistory(snapshot, t)))
            .ToList();

    /// <summary>
    /// When no rule matches: the category this same description (and direction of money) has had
    /// before, if at least two past rows say so and at least three quarters of them agree.
    /// </summary>
    public static CategorySuggestion? FromHistory(FinanceSnapshot snapshot, FinanceTransaction t)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(t);
        var key = HistoryKey(t.Description);
        if (key.Length < 3) return null;
        var past = snapshot.Transactions
            .Where(p => p.SheetRow != t.SheetRow && !p.NeedsCategory && p.Category is not null && p.IsIncome == t.IsIncome && HistoryKey(p.Description) == key)
            .ToList();
        if (past.Count < 2) return null;
        var top = past.GroupBy(p => p.Category!, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).First();
        if (top.Count() * 4 < past.Count * 3) return null;
        var needWant = top.Select(p => p.NeedWant).OfType<string>().GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        return new CategorySuggestion(top.Key, needWant, "from past rows", t.Description);
    }

    /// <summary>The description without digits, order numbers and punctuation, so "Venmo cashout 12/09" matches "Venmo cashout".</summary>
    private static string HistoryKey(string description) =>
        string.Join(' ', new string([.. description.ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4));

    /// <summary>
    /// The longest rule pattern found in the description wins ("CAPITAL ONE AUTOPAY" beats "CAPITAL ONE").
    /// Rules without a category (transfers excluded from spending) don't suggest one.
    /// </summary>
    public static CategorySuggestion? Suggest(IReadOnlyList<CategoryRule> rules, string description)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var match = rules
            .Where(r => r.Category is not null && r.Pattern.Length >= 3 && description.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Pattern.Length)
            .FirstOrDefault();
        return match is null ? null : new CategorySuggestion(match.Category!, match.NeedWant, match.Confidence, match.Pattern);
    }

    /// <summary>
    /// Every category in use, for the "pick another" list, most used first. With <paramref name="moneyIn"/>,
    /// only those used on that kind of row, so a purchase isn't offered "Paycheck".
    /// </summary>
    public static IReadOnlyList<string> Categories(FinanceSnapshot snapshot, bool? moneyIn = null) =>
        snapshot.Transactions.Where(t => t.Category is not null && !t.NeedsCategory && (moneyIn is null || t.IsIncome == moneyIn))
            .GroupBy(t => t.Category!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Key)
            .ToList();

    public static IReadOnlyList<FinanceTransaction> Filter(FinanceSnapshot snapshot, TransactionFilter filter)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        IEnumerable<FinanceTransaction> q = snapshot.Transactions;
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var words = filter.Query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q = q.Where(t => words.All(w => $"{t.Description} {t.Category} {t.Account}".Contains(w, StringComparison.OrdinalIgnoreCase)));
        }
        if (!string.IsNullOrWhiteSpace(filter.Category)) q = q.Where(t => string.Equals(t.Category, filter.Category, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(filter.Account)) q = q.Where(t => string.Equals(t.Account, filter.Account, StringComparison.OrdinalIgnoreCase));
        if (filter.Month is { } m) q = q.Where(t => t.Date.Year == m.Year && t.Date.Month == m.Month);
        if (filter.OnlyNeedsCategory) q = q.Where(t => t.NeedsCategory);
        return q.OrderByDescending(t => t.Date).ThenByDescending(t => t.SheetRow).ToList();
    }

    /// <summary>Monthly cost of active recurring charges, from the sheet's monthly equivalents.</summary>
    public static decimal RecurringPerMonth(FinanceSnapshot snapshot) =>
        snapshot.RecurringCharges.Where(r => !string.Equals(r.Status, "Inactive", StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.MonthlyEquivalent ?? r.Amount);

    /// <summary>
    /// Accounts grouped as Cash, Investing, Other, Credit cards and Loans, biggest first, each with
    /// its total. Accounts at exactly $0 (paid-off cards, settled checks) are left out and counted
    /// in <paramref name="hiddenAtZero"/>.
    /// </summary>
    public static IReadOnlyList<AccountGroup> AccountGroups(FinanceSnapshot snapshot, out int hiddenAtZero)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        hiddenAtZero = snapshot.Accounts.Count(a => a.Balance == 0);
        string[] order = ["Cash", "Investing", "Other", "Credit cards", "Loans"];
        return [.. snapshot.Accounts.Where(a => a.Balance != 0)
            .GroupBy(GroupOf)
            .OrderBy(g => Array.IndexOf(order, g.Key))
            .Select(g => new AccountGroup(g.Key, g.First().Class == BalanceClass.Liability, g.Sum(a => a.Balance),
                [.. g.OrderByDescending(a => Math.Abs(a.Balance))]))];
    }

    /// <summary>Cash, Investing, Other, Credit cards or Loans.</summary>
    public static string GroupOf(FinanceAccount a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var type = (a.AccountType ?? "") + " " + a.Name;
        bool Has(params string[] words) => words.Any(w => type.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (a.Class == BalanceClass.Liability) return Has("card") ? "Credit cards" : "Loans";
        if (Has("retire", "invest", "brokerage", "401", "ira", "hsa", "stock", "crypto")) return "Investing";
        if (Has("checking", "saving", "cash", "wallet", "venmo", "paypal", "money market")) return "Cash";
        return "Other";
    }
}
