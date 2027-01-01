namespace LifeHub.Core.Finance;

/// <summary>
/// One row of the Transactions tab. Amounts are positive in the sheet; <see cref="Type"/> says how
/// they count. <see cref="NetSpending"/>, <see cref="SpendingMonth"/> and <see cref="BudgetSection"/>
/// are the sheet's own calculated columns, used as-is so LifeHub's totals match the sheet's.
/// </summary>
public sealed record FinanceTransaction(
    int SheetRow,
    DateOnly Date,
    string Description,
    decimal Amount,
    string? Type,
    string? Category,
    string? Account,
    string? NeedWant,
    bool Recurring,
    bool Cleared,
    DateOnly? SpendingMonth,
    decimal? NetSpending,
    string? BudgetSection,
    string? Notes)
{
    /// <summary>A transfer has no direction in the sheet; it is displayed neutrally, outside income and outflow totals.</summary>
    public bool IsTransfer => string.Equals(Type, "Transfer", StringComparison.OrdinalIgnoreCase);

    /// <summary>Income and refunds are money in. Transfers are handled separately.</summary>
    public bool IsIncome => string.Equals(Type, "Income", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Type, "Refund", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Waiting for a category: blank, or the sheet's "Uncategorized" section. Income and transfers
    /// (paychecks, card payments, Venmo cashouts) leave Category blank on purpose because they aren't
    /// spending, and a $0.00 placeholder row has nothing to categorize, so none of those count.
    /// </summary>
    public bool NeedsCategory => !IsUncategorizedByDesign
        && (Category is null
            || string.Equals(Category, "Uncategorized", StringComparison.OrdinalIgnoreCase)
            || string.Equals(BudgetSection, "Uncategorized", StringComparison.OrdinalIgnoreCase));

    private bool IsUncategorizedByDesign => Amount == 0
        || (Category is null && (string.Equals(Type, "Income", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Type, "Transfer", StringComparison.OrdinalIgnoreCase)));
}

public enum BalanceClass { Asset, Liability }

public sealed record FinanceAccount(string Name, string? Institution, string? AccountType, BalanceClass Class, decimal Balance, DateOnly? AsOf, string? Notes);

public sealed record RecurringCharge(string Name, decimal Amount, string? Cadence, string? Status, decimal? MonthlyEquivalent, DateOnly? NextDate)
{
    public string? Account { get; init; }
    public int SheetRow { get; init; }
    public string? StatusColumn { get; init; }
}

public sealed record FinanceGoal(string Name, decimal Target, decimal Allocated, decimal? MonthlyPlan, string? Status, string? Notes)
{
    public decimal Progress => Target <= 0 ? (Allocated > 0 ? 1 : 0) : Math.Min(1, Allocated / Target);
}

/// <summary>A row of the Recurring Bills "Upcoming calendar" table. <see cref="SheetRow"/> is where Paid is written.</summary>
public sealed record UpcomingBill(int SheetRow, string Name, decimal? Amount, DateOnly? DueDate, string? Type, string? Status, bool Paid, string? PaidColumn)
{
    /// <summary>The sheet cell before display-only statement/balance substitution. Used for stale-row checks.</summary>
    public decimal? SourceAmount { get; init; } = Amount;
    public string? StatusColumn { get; init; }
}

public sealed record NetWorthSnapshot(DateOnly Month, decimal Assets, decimal Liabilities, decimal NetWorth, string? Notes);

/// <summary>An open item from the Review Inbox tab (things the owner has to look into).</summary>
public sealed record ReviewItem(string Item, string? Amount, string? CurrentTreatment, string? NextAction, string Status);

/// <summary>A row of the Categorization Rules tab: a merchant or description pattern and what it means.</summary>
public sealed record CategoryRule(string Pattern, string? MatchField, string? Type, string? Category, string? NeedWant, string? BudgetSection, string? Confidence, string? Notes);

/// <summary>Everything LifeHub reads from the sheet at one moment. Held in memory only; never stored.</summary>
public sealed record FinanceSnapshot(
    IReadOnlyList<FinanceTransaction> Transactions,
    IReadOnlyList<FinanceAccount> Accounts,
    IReadOnlyList<RecurringCharge> RecurringCharges,
    IReadOnlyList<FinanceGoal> Goals,
    IReadOnlyList<UpcomingBill> Bills,
    IReadOnlyList<NetWorthSnapshot> NetWorth,
    IReadOnlyList<ReviewItem> ReviewItems,
    IReadOnlyList<CategoryRule> Rules,
    DateTimeOffset ReadAt,
    string SourceName,
    IReadOnlyList<string> Problems)
{
    /// <summary>
    /// The headline figures from the sheet's own Dashboard tab ("Left to spend", "Spent so far"…),
    /// exactly as the sheet works them out, so LifeHub leads with the same numbers the owner sees there.
    /// Empty when the sheet has no Dashboard tab.
    /// </summary>
    public IReadOnlyList<SheetFigure> Figures { get; init; } = [];

    /// <summary>The Dashboard's explicitly selected month. Read time is not a reporting period.</summary>
    public DateOnly? DashboardMonth { get; init; }

    /// <summary>A Dashboard figure by its label, ignoring case ("Left to spend").</summary>
    public SheetFigure? Figure(string label) =>
        Figures.FirstOrDefault(f => f.Label.StartsWith(label, StringComparison.OrdinalIgnoreCase));

    public static FinanceSnapshot Empty(string source, DateTimeOffset at, params string[] problems) =>
        new([], [], [], [], [], [], [], [], at, source, problems);

    /// <summary>
    /// The read failed outright: nothing came back but the problem. Pages show the problem and no
    /// figures, because a $0 total would read as real.
    /// </summary>
    public bool Failed => Transactions.Count == 0 && Accounts.Count == 0 && Problems.Count > 0;
}

/// <summary>One tile of the sheet's Dashboard: its label, the value as the sheet shows it, and the line under it.</summary>
public sealed record SheetFigure(string Label, string Value, string? Note)
{
    public decimal? Money => SheetValues.Money(Value);
}
