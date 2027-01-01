namespace LifeHub.Core.Finance;

/// <summary>
/// The layout of the owner's budget workbook: which tabs LifeHub reads and the headers that
/// identify each table. Tables are found by header, so only these names have to stay stable.
/// </summary>
public static class BudgetSheet
{
    public const string TransactionsTab = "Transactions";
    public const string AccountsTab = "Accounts & Goals";
    public const string BillsTab = "Recurring Bills";
    public const string NetWorthTab = "Net Worth History";
    public const string ReviewTab = "Review Inbox";
    public const string RulesTab = "Categorization Rules";
    /// <summary>The sheet's own summary tab. Optional: only its headline tiles are read.</summary>
    public const string DashboardTab = "Dashboard";

    /// <summary>The Dashboard tiles LifeHub leads with, by the label the sheet gives them.</summary>
    public static IReadOnlyList<string> FigureLabels { get; } =
        ["Left to spend", "Spent so far", "Bills due", "Checking after bills", "Take-home", "Net worth", "Emergency runway", "Savings rate"];

    /// <summary>The ranges fetched in one batch. Wide enough for the tables' current size with room to grow.</summary>
    public static IReadOnlyList<string> Ranges { get; } =
    [
        $"'{TransactionsTab}'!A1:Z5000",
        $"'{AccountsTab}'!A1:Z300",
        $"'{BillsTab}'!A1:P400",
        $"'{NetWorthTab}'!A1:P400",
        $"'{ReviewTab}'!A1:H400",
        $"'{RulesTab}'!A1:N500",
    ];

    /// <summary>Read on its own, after the main batch, so a sheet without a Dashboard tab still loads.</summary>
    public static string DashboardRange => $"'{DashboardTab}'!A1:N20";

    /// <summary>Columns LifeHub may write on a transaction row (after the owner confirms).</summary>
    public const string CategoryColumn = "Category";
    public const string NeedWantColumn = "Need / Want";

    /// <summary>Builds a snapshot from the grids of <see cref="Ranges"/>, keyed by tab name.</summary>
    public static FinanceSnapshot Parse(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> tabs, DateTimeOffset readAt, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        var problems = new List<string>();
        IReadOnlyList<IReadOnlyList<string>> Tab(string name)
        {
            if (tabs.TryGetValue(name, out var grid)) return grid;
            problems.Add($"The {name} tab wasn't found.");
            return [];
        }
        IReadOnlyList<SheetTableRow> Table(string tab, string[] required, string key, int blanks = 0)
        {
            var rows = SheetTable.Read(Tab(tab), required, key, maxBlankRows: blanks);
            if (rows.Count == 0 && tabs.ContainsKey(tab)) problems.Add($"No rows under \"{string.Join(", ", required)}\" on {tab}.");
            return rows;
        }

        var transactions = Table(TransactionsTab, ["Date", "Description", "Amount", "Type", "Category"], "Date")
            .Select(r => SheetValues.Date(r["Date"]) is { } date && SheetValues.Money(r["Amount"]) is { } amount
                ? new FinanceTransaction(r.SheetRow, date, r["Description"] ?? "", amount, r["Type"], r["Category"], r["Account"], r["Need / Want"],
                    SheetValues.Bool(r["Recurring?"]), SheetValues.Bool(r["Cleared?"]), SheetValues.Month(r["Spending Month"]),
                    SheetValues.Money(r["Net spending"]), r["Budget section"], r["Transaction notes"])
                : null)
            .OfType<FinanceTransaction>()
            .ToList();

        var accounts = Table(AccountsTab, ["Account", "Institution", "Balance class", "Balance"], "Account", blanks: 2)
            .Select(r => SheetValues.Money(r["Balance"]) is { } bal
                ? new FinanceAccount(r["Account"]!, r["Institution"], r["Account type"],
                    string.Equals(r["Balance class"], "Liability", StringComparison.OrdinalIgnoreCase) ? BalanceClass.Liability : BalanceClass.Asset,
                    bal, SheetValues.Date(r["As of / basis"]), r["Notes"])
                : null)
            .OfType<FinanceAccount>()
            .ToList();

        var recurring = Table(AccountsTab, ["Recurring charge", "Cadence", "Monthly equivalent"], "Recurring charge")
            .Select(r => new RecurringCharge(r["Recurring charge"]!, SheetValues.Money(r["Amount"]) ?? 0, r["Cadence"], r["Status"],
                SheetValues.Money(r["Monthly equivalent"]), SheetValues.Date(r["Next date"])) { SheetRow = r.SheetRow, StatusColumn = r.ColumnLetter("Status"), Account = r["Account"] })
            .ToList();

        var goals = Table(AccountsTab, ["Goal", "Target", "Allocated / YTD"], "Goal")
            .Select(r => new FinanceGoal(r["Goal"]!, SheetValues.Money(r["Target"]) ?? 0, SheetValues.Money(r["Allocated / YTD"]) ?? 0,
                SheetValues.Money(r["Monthly plan"]), r["Status"], r["Notes"]))
            .ToList();

        var bills = Table(BillsTab, ["Name", "Due date", "Paid"], "Name")
            .Select(r => new UpcomingBill(r.SheetRow, r["Name"]!, SheetValues.Money(r["Amount"]), SheetValues.Date(r["Due date"]), r["Type"], r["Status"],
                SheetValues.Bool(r["Paid"]), r.ColumnLetter("Paid")) { StatusColumn = r.ColumnLetter("Status") })
            .ToList();
        bills = CardBillsAtFullAmount(bills, accounts,
            Table(BillsTab, ["Day", "Bill"], "Bill")
                .Select(r => (Bill: r["Bill"]!, Amount: SheetValues.Money(r["Amount"])))
                .Where(x => x.Amount is not null)
                .Select(x => (x.Bill, x.Amount!.Value))
                .ToList());

        var netWorth = Table(NetWorthTab, ["Month", "Assets", "Liabilities", "Net worth"], "Month")
            .Select(r => SheetValues.Month(r["Month"]) is { } m && SheetValues.Money(r["Net worth"]) is { } nw
                ? new NetWorthSnapshot(m, SheetValues.Money(r["Assets"]) ?? 0, SheetValues.Money(r["Liabilities"]) ?? 0, nw, r["Notes"])
                : null)
            .OfType<NetWorthSnapshot>()
            .OrderBy(s => s.Month)
            .ToList();

        var review = Table(ReviewTab, ["Item", "Next action", "Status"], "Item")
            .Select(r => new ReviewItem(r["Item"]!, r["Amount / status"], r["Current treatment"], r["Next action"], r["Status"] ?? "Open"))
            .ToList();

        var rules = Table(RulesTab, ["Categorization Rules", "Match field"], "Categorization Rules")
            .Select(r => new CategoryRule(r["Categorization Rules"]!, r["Match field"], r["Suggested type"], r["PCC category"], r["Need / Want"],
                r["Budget section"], r["Confidence"], r["Notes"]))
            .ToList();

        return new FinanceSnapshot(transactions, accounts, recurring, goals, bills, netWorth, review, rules, readAt, sourceName, problems)
        {
            Figures = tabs.TryGetValue(DashboardTab, out var dashboard) ? Figures(dashboard) : [],
            DashboardMonth = dashboard is not null ? ReportingMonth(dashboard) : null,
        };
    }

    /// <summary>Read the selected month beside its label; never infer it from an as-of date.</summary>
    public static DateOnly? ReportingMonth(IReadOnlyList<IReadOnlyList<string>> grid)
    {
        foreach (var row in grid)
            for (var c = 0; c + 1 < row.Count; c++)
            {
                var label = row[c].Trim().TrimEnd('▸', '▶', ':', ' ').Trim();
                if (label.Equals("Month", StringComparison.OrdinalIgnoreCase)
                    || label.Equals("Reporting month", StringComparison.OrdinalIgnoreCase)
                    || label.Equals("Budget month", StringComparison.OrdinalIgnoreCase))
                {
                    var date = SheetValues.Month(row[c + 1]) ?? SheetValues.Date(row[c + 1]);
                    return date is { } d ? new DateOnly(d.Year, d.Month, 1) : null;
                }
            }
        return null;
    }

    /// <summary>
    /// The Dashboard's tiles: a cell whose text starts with one of <see cref="FigureLabels"/>, with
    /// the value in the cell below it and the note below that. A tile that isn't there is left out.
    /// </summary>
    public static IReadOnlyList<SheetFigure> Figures(IReadOnlyList<IReadOnlyList<string>> grid)
    {
        var figures = new List<SheetFigure>();
        string? Cell(int r, int c) => r < grid.Count && c < grid[r].Count ? SheetValues.Text(grid[r][c]) : null;
        foreach (var label in FigureLabels)
        {
            for (var r = 0; r < grid.Count && figures.All(f => f.Label != label); r++)
            {
                for (var c = 0; c < grid[r].Count; c++)
                {
                    var text = SheetValues.Text(grid[r][c]);
                    // The tile's own label is short; a sentence that only mentions it ("Left to spend is…") isn't one.
                    if (text is null || text.Length > 40 || !text.StartsWith(label, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Cell(r + 1, c) is not { Length: <= 16 } value) continue;
                    figures.Add(new SheetFigure(label, value, Cell(r + 2, c)));
                    break;
                }
            }
        }
        return figures;
    }

    /// <summary>
    /// Credit cards are paid in full, so a card's "Minimum payment" row shows the statement balance:
    /// the "&lt;card&gt; statement" line of the Next 30 days table, or else the card's balance on
    /// Accounts &amp; Goals. The minimum is only a fallback when neither is there.
    /// </summary>
    internal static List<UpcomingBill> CardBillsAtFullAmount(
        List<UpcomingBill> bills, IReadOnlyList<FinanceAccount> accounts, IReadOnlyList<(string Bill, decimal Amount)> next30)
    {
        return bills.Select(b =>
        {
            var card = accounts.FirstOrDefault(a => a.Class == BalanceClass.Liability
                && string.Equals(a.AccountType, "Credit card", StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            var isMinimum = b.Type?.Contains("minimum", StringComparison.OrdinalIgnoreCase) == true;
            if (card is null && !isMinimum) return b;

            var statement = next30
                .Where(x => x.Bill.StartsWith(b.Name, StringComparison.OrdinalIgnoreCase)
                    && x.Bill.Contains("statement", StringComparison.OrdinalIgnoreCase))
                .Select(x => (decimal?)x.Amount)
                .FirstOrDefault();
            var full = statement ?? card?.Balance;
            return full is { } amount ? b with { Amount = amount, Type = "Card statement" } : b;
        }).ToList();
    }
}
