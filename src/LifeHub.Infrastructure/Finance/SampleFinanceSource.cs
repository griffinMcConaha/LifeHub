using LifeHub.Core.Finance;

namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// Fictional figures for the demo and for an instance with no sheet connected. Dates follow the
/// clock so the dashboard always looks current. "Writes" change this in-memory copy only.
/// </summary>
public sealed class SampleFinanceSource(TimeProvider clock) : IFinanceSource
{
    private readonly Lock _gate = new();
    private List<FinanceTransaction>? _transactions;
    private List<UpcomingBill>? _bills;
    private List<RecurringCharge>? _recurring;

    public string Name => "Sample data";
    public bool IsSample => true;
    public bool CanWrite => true;

    public Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        lock (_gate)
        {
            _transactions ??= Transactions(today);
            _bills ??= Bills(today).Select(b => b with { StatusColumn = "F" }).ToList();
            _recurring ??= Recurring(today).Select((r, i) => r with { SheetRow = i + 1, StatusColumn = "D" }).ToList();
            var snapshot = new FinanceSnapshot(
                [.. _transactions], Accounts(today), [.. _recurring], Goals(), [.. _bills], NetWorth(today), Review(), Rules(),
                clock.GetUtcNow(), Name, []);
            return Task.FromResult(snapshot with { Figures = Figures(snapshot, today), DashboardMonth = new DateOnly(today.Year, today.Month, 1) });
        }
    }

    public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        lock (_gate)
        {
            var i = _transactions?.FindIndex(t => t.SheetRow == transaction.SheetRow) ?? -1;
            if (i < 0) return Task.FromResult(new WriteResult(WriteOutcome.RowChanged, "That transaction is gone."));
            var section = needWant switch { "Need" => "Essentials", "Want" => "Discretionary", _ => "Essentials" };
            _transactions![i] = _transactions[i] with { Category = category, NeedWant = needWant ?? _transactions[i].NeedWant, BudgetSection = section };
        }
        return Task.FromResult(new WriteResult(WriteOutcome.Written, $"{transaction.Description}: {category}"));
    }

    public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bill);
        lock (_gate)
        {
            var i = _bills?.FindIndex(b => b.SheetRow == bill.SheetRow) ?? -1;
            if (i < 0) return Task.FromResult(new WriteResult(WriteOutcome.RowChanged, "That bill is gone."));
            _bills![i] = _bills[i] with { Paid = true };
        }
        return Task.FromResult(new WriteResult(WriteOutcome.Written, $"{bill.Name} marked paid"));
    }

    public Task<WriteResult> StopRecurringAsync(RecurringCharge charge, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var i = _recurring?.FindIndex(r => r.SheetRow == charge.SheetRow && r.Name == charge.Name) ?? -1;
            if (i < 0) return Task.FromResult(new WriteResult(WriteOutcome.RowChanged, "That recurring row changed."));
            _recurring![i] = _recurring[i] with { Status = "Inactive" };
        }
        return Task.FromResult(new WriteResult(WriteOutcome.Written, charge.Name + " marked stopped."));
    }

    public Task<WriteResult> StopBillAsync(UpcomingBill bill, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var i = _bills?.FindIndex(b => b.SheetRow == bill.SheetRow && b.Name == bill.Name && b.DueDate == bill.DueDate) ?? -1;
            if (i < 0) return Task.FromResult(new WriteResult(WriteOutcome.RowChanged, "That bill changed."));
            _bills![i] = _bills[i] with { Status = "Inactive" };
        }
        return Task.FromResult(new WriteResult(WriteOutcome.Written, bill.Name + " marked stopped."));
    }

    public Task<WriteResult> AppendTransactionsAsync(IReadOnlyList<NewTransaction> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        lock (_gate)
        {
            _transactions ??= Transactions(DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
            var next = _transactions.Count == 0 ? 5 : _transactions.Max(t => t.SheetRow) + 1;
            foreach (var r in rows)
            {
                var month = new DateOnly(r.Date.Year, r.Date.Month, 1);
                decimal? net = r.Type switch { "Expense" => r.Amount, "Refund" => -r.Amount, _ => 0 };
                _transactions.Add(new FinanceTransaction(next++, r.Date, r.Description, r.Amount, r.Type, r.Category, r.Account, r.NeedWant,
                    false, false, month, net, r.BudgetSection ?? (r.Category is null ? null : "Essentials"), r.Notes));
            }
        }
        return Task.FromResult(new WriteResult(WriteOutcome.Written, rows.Count == 1 ? "1 row added" : $"{rows.Count} rows added"));
    }

    /// <summary>Dashboard tiles worked out the way the owner's sheet does, against a $2,400 monthly plan.</summary>
    private static List<SheetFigure> Figures(FinanceSnapshot s, DateOnly today)
    {
        const decimal plan = 2_400m;
        var spent = FinanceViews.Month(s, today).Spent;
        var daysLeft = DateTime.DaysInMonth(today.Year, today.Month) - today.Day + 1;
        var left = plan - spent;
        var bills = FinanceViews.BillsDue(s, today, 30).Sum(b => b.Amount ?? 0);
        var checking = s.Accounts.Where(a => string.Equals(a.AccountType, "Checking", StringComparison.OrdinalIgnoreCase)).Sum(a => a.Balance);
        static string W(decimal v) => (v < 0 ? "-$" : "$") + Math.Abs(Math.Round(v)).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        return
        [
            new("Left to spend", W(left), left > 0 ? $"{W(left / daysLeft)}/day for the {daysLeft} days left" : "Over plan"),
            new("Spent so far", W(spent), spent <= plan ? $"{W(plan - spent)} under plan" : $"{W(spent - plan)} over plan"),
            new("Bills due", W(bills), "Next 30 days"),
            new("Checking after bills", W(checking - bills), checking >= bills ? "Covers the bills due" : "Short of the bills due"),
        ];
    }

    private static List<FinanceTransaction> Transactions(DateOnly today)
    {
        var rows = new List<FinanceTransaction>();
        var row = 5;
        void Add(DateOnly d, string desc, decimal amount, string type, string? cat, string account, string? nw, string section)
        {
            var spend = type switch { "Expense" => amount, "Refund" => -amount, _ => 0m };
            rows.Add(new FinanceTransaction(row++, d, desc, amount, type, cat, account, nw, false, true,
                new DateOnly(d.Year, d.Month, 1), spend, cat is null ? "Uncategorized" : section, null));
        }

        // Three months of a modest, fictional budget: weekly pay, rent, groceries, fuel, a few wants.
        for (var m = 2; m >= 0; m--)
        {
            var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-m);
            var last = m == 0 ? today : first.AddMonths(1).AddDays(-1);
            for (var d = first; d <= last; d = d.AddDays(1))
            {
                var day = d.Day;
                if (d.DayOfWeek == DayOfWeek.Friday) Add(d, "Payroll deposit", 980.00m, "Income", "Paycheck", "Checking", null, "Excluded");
                if (day == 1) Add(d, "Rent", 950.00m, "Expense", "Rent", "Checking", "Need", "Essentials");
                if (day == 3) Add(d, "Internet", 50.00m, "Expense", "Utilities", "Checking", "Need", "Essentials");
                if (day % 6 == 2 && m > 0) Add(d, "GREEN GROCER #12", 48.20m + day, "Expense", "Groceries", "Rewards card", "Need", "Essentials");
                if (day % 9 == 4 && m > 0) Add(d, "SUNOCO 0412 FUEL", 36.40m + day % 5, "Expense", "Gas", "Rewards card", "Need", "Essentials");
                if ((day == 12 || day == 25) && m > 0) Add(d, "Record shop", 28.00m, "Expense", "Entertainment & hobbies", "Rewards card", "Want", "Discretionary");
                if (day == 18) Add(d, "Music streaming", 11.99m, "Expense", "Subscriptions", "Rewards card", "Want", "Discretionary");
                if (day == 20 && m > 0) Add(d, "Transfer to House fund", 400.00m, "Savings", "House down payment", "Checking", "Need", "Goals & buffer");
            }
        }

        // A small storage plan that went up a dollar this month, and isn't on the recurring table.
        for (var m = 2; m >= 0; m--)
        {
            var d = new DateOnly(today.Year, today.Month, 2).AddMonths(-m);
            if (d <= today) Add(d, "CLOUDBOX STORAGE", m == 0 ? 3.99m : 2.99m, "Expense", "Subscriptions", "Rewards card", "Want", "Discretionary");
        }

        // Two charges that stand out: a record-shop splurge and a first visit to a garage.
        Add(today.AddDays(-10), "Record shop", 112.00m, "Expense", "Entertainment & hobbies", "Rewards card", "Want", "Discretionary");
        Add(today.AddDays(-8), "HARBOR AUTO REPAIR", 286.40m, "Expense", "Car", "Checking", "Need", "Essentials");

        // This month, a few still waiting for a category.
        Add(today.AddDays(-6), "GREEN GROCER #12", 64.18m, "Expense", "Groceries", "Rewards card", "Need", "Essentials");
        Add(today.AddDays(-5), "Noodle bar", 13.85m, "Expense", "Dining out", "Rewards card", "Want", "Discretionary");
        Add(today.AddDays(-3), "Sunoco 2231", 41.02m, "Expense", null, "Rewards card", null, "");
        Add(today.AddDays(-2), "STEAM PURCHASE", 19.99m, "Expense", null, "Rewards card", null, "");
        Add(today.AddDays(-1), "VENMO PAYMENT 1042", 25.00m, "Expense", null, "Checking", null, "");
        rows[^1] = rows[^1] with { Notes = "Shared dinner with friends. This fictional note is intentionally long enough to exercise the expandable transaction preview on a narrow phone screen without overlapping the category and account below it." };
        Add(today, "Wallet cashout", 45.00m, "Transfer", null, "Checking", null, "Excluded");
        return rows;
    }

    private static List<FinanceAccount> Accounts(DateOnly today) =>
    [
        new("Checking", "Sample Credit Union", "Checking", BalanceClass.Asset, 2240.18m, today.AddDays(-2), null),
        new("High-yield savings", "Sample Bank", "HYSA", BalanceClass.Asset, 14600.00m, today.AddDays(-6), "3.5% APY"),
        new("Roth IRA", "Sample Broker", "Retirement", BalanceClass.Asset, 4620.00m, today.AddDays(-6), null),
        new("Brokerage", "Sample Broker", "Taxable brokerage", BalanceClass.Asset, 2480.00m, today.AddDays(-6), null),
        new("Rewards card", "Sample Bank", "Credit card", BalanceClass.Liability, 412.60m, today.AddDays(-1), "Paid in full monthly."),
        new("Student loan", "Sample Servicer", "Student loan", BalanceClass.Liability, 6800.00m, today.AddDays(-12), null),
    ];

    private static List<RecurringCharge> Recurring(DateOnly today) =>
    [
        new("Music streaming", 11.99m, "Monthly", "Active", 11.99m, NextOn(today, 18)),
        new("Phone", 45.00m, "Monthly", "Active", 45.00m, NextOn(today, 22)),
        new("Car insurance", 98.00m, "Monthly", "Active", 98.00m, NextOn(today, 28)),
        new("Weekly investing", 15.00m, "Weekly", "Active", 65.00m, today.AddDays(((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7)),
    ];

    private static List<FinanceGoal> Goals() =>
    [
        new("Emergency fund", 9000m, 9000m, 0m, "Funded", "Six months of essentials."),
        new("House down payment", 20000m, 6800m, 400m, "Active", null),
        new("Roth IRA contributions", 7500m, 4620m, 500m, "Active", null),
        new("Next car", 8000m, 1500m, 150m, "Active", null),
    ];

    private static List<UpcomingBill> Bills(DateOnly today)
    {
        var row = 18;
        UpcomingBill B(string name, decimal amount, DateOnly due, string type, bool paid = false) => new(row++, name, amount, due, type, "Active", paid, "G");
        return
        [
            B("Internet", 50m, NextOn(today, 3).AddMonths(-1), "Utility", paid: true),
            B("Student loan", 83.89m, today.AddDays(2), "Loan"),
            B("Music streaming", 11.99m, NextOn(today, 18), "Subscription"),
            B("Phone", 45m, NextOn(today, 22), "Recurring commitment"),
            B("Car insurance", 98m, NextOn(today, 28), "Insurance"),
            B("Rent", 950m, NextOn(today, 1), "Housing"),
        ];
    }

    private static List<NetWorthSnapshot> NetWorth(DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        decimal[] nets = [14100, 14650, 15420, 15980, 16330];
        return nets.Select((n, i) => new NetWorthSnapshot(month.AddMonths(i - nets.Length), n + 6900, 6900, n, null)).ToList();
    }

    private static List<ReviewItem> Review() =>
    [
        new("Venmo payment with no note", "$25.00", "Uncategorized.", "Add what it was for.", "Needs input"),
        new("Retirement contribution", null, "Waiting for the statement.", "Check next statement.", "Monitoring"),
    ];

    private static List<CategoryRule> Rules() =>
    [
        new("Sunoco", "Merchant", "Expense", "Gas", "Need", "Essential", "High", null),
        new("GREEN GROCER", "Merchant", "Expense", "Groceries", "Need", "Essential", "High", null),
        new("STEAM", "Merchant", "Expense", "Entertainment & hobbies", "Want", "Discretionary", "Medium", null),
    ];

    private static DateOnly NextOn(DateOnly today, int day)
    {
        var d = new DateOnly(today.Year, today.Month, Math.Min(day, DateTime.DaysInMonth(today.Year, today.Month)));
        return d >= today ? d : d.AddMonths(1);
    }
}
