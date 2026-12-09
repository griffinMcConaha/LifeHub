namespace LifeHub.Tests.TestSupport;

/// <summary>
/// A fictional budget workbook laid out like the real one: titles and "at a glance" blocks above
/// the tables, tables side by side, blank rows inside a table, section titles below. No real figures.
/// </summary>
public static class SampleBudgetWorkbook
{
    private static IReadOnlyList<string> R(params string[] cells) => cells;

    public static IReadOnlyList<IReadOnlyList<string>> Transactions { get; } =
    [
        R("Transactions"),
        R("Log activity here — amounts stay positive, Type controls treatment."),
        R("ENTRY FIELDS   ·   6 logged", "", "", "", "", "", "", "", "", "", "", "", "", "TRANSACTIONS"),
        R("Date", "Description", "Amount", "Type", "Category", "Account", "Need / Want", "Recurring?", "Source", "Cleared?", "Spending Month", "Net spending", "Budget section", "Transaction notes"),
        R("11/28/2026", "Payroll deposit", "$1,200.00", "Income", "Paycheck", "Checking", "", "Yes", "Bank CSV", "TRUE", "Nov 2026", "$0.00", "Excluded", ""),
        R("11/30/2026", "SUNOCO 0412 FUEL", "$38.10", "Expense", "Gas", "Rewards card", "Need", "No", "Card CSV", "TRUE", "Nov 2026", "$38.10", "Essentials", ""),
        R("12/2/2026", "GREEN GROCER #12", "$64.18", "Expense", "Groceries", "Rewards card", "Need", "No", "Card CSV", "TRUE", "Dec 2026", "$64.18", "Essentials", ""),
        R("12/3/2026", "STEAM PURCHASE", "$19.99", "Expense", "", "Rewards card", "", "No", "Card CSV", "FALSE", "Dec 2026", "$19.99", "Uncategorized", ""),
        R("12/4/2026", "CARD CO AUTOPAY PYMT", "$402.00", "Transfer", "", "Checking", "", "No", "Bank CSV", "TRUE", "Dec 2026", "$0.00", "Uncategorized", ""),
        R("12/5/2026", "Sunoco 2231", "$41.02", "Expense", "", "Rewards card", "", "No", "Card CSV", "FALSE", "Dec 2026", "$41.02", "Uncategorized", ""),
        R("12/6/2026", "Refund — headphones", "$15.00", "Refund", "Electronics", "Rewards card", "Want", "No", "Card CSV", "TRUE", "Dec 2026", "-$15.00", "Discretionary", ""),
        R("not a date", "Broken row", "$1.00", "Expense"),
    ];

    public static IReadOnlyList<IReadOnlyList<string>> Accounts { get; } =
    [
        R("Accounts & Goals"),
        R("Source inputs for balances."),
        R(),
        R("ACCOUNTS & GOALS AT A GLANCE", "", "", "", "", "", "", "", "", "", "", "", "", "← Dashboard"),
        R("CASH ON HAND", "", "INVESTED"),
        R("$9,999", "", "$1,000"),
        R(),
        R("ACCOUNTS", "", "", "", "", "", "", "", "RECURRING CHARGES"),
        R("Account", "Institution", "Account type", "Balance class", "Balance", "As of / basis", "Notes", "", "Recurring charge", "Amount", "Cadence", "Status", "Monthly equivalent", "Next date", "Annualized"),
        R("Rewards card", "Sample Bank", "Credit card", "Liability", "$250.70", "Nov 29, 2026", "Paid in full.", "", "Music streaming", "$11.99", "Monthly", "Active", "$11.99", "12/18/2026", "$143.88"),
        R("Checking", "Sample Credit Union", "Checking", "Asset", "$1,500.00", "Dec 1, 2026", "", "", "Weekly investing", "$15.00", "Weekly", "Active", "$65.00", "12/1/2026", "$780.00"),
        R("", "", "", "", "", "", "", "", "Old gym", "$25.00", "Monthly", "Inactive", "$25.00", "", "$300.00"),
        R("High-yield savings", "Sample Bank", "HYSA", "Asset", "$12,000.00", "Dec 3, 2026", "3.5% APY", "", "GOALS & SINKING FUNDS"),
        R("Student loan", "Sample Servicer", "Student loan", "Liability", "$5,000.00", "Dec 3, 2026", "", "", "Goal", "Target", "Allocated / YTD", "Monthly plan", "Status", "Notes", "Progress"),
        R("Brokerage", "Sample Broker", "Taxable brokerage", "Asset", "$2,000.00", "Dec 3, 2026", "", "", "Emergency fund", "$6,000.00", "$6,000.00", "$0.00", "Funded", "", "100.0%"),
        R("", "", "", "", "", "", "", "", "House down payment", "$20,000.00", "$5,000.00", "$500.00", "Active", "", "25.0%"),
        R("", "", "", "", "", "", "", "", "Closed goal", "$0.00", "$0.00", "$0.00", "Closed", "", ""),
        R(),
        R(),
        R(),
        R("GOALS & RECURRING CHARGES — WHERE TO FIND THEM"),
    ];

    public static IReadOnlyList<IReadOnlyList<string>> Bills { get; } =
    [
        R("Recurring Bills"),
        R(),
        R("TRACKED MONTHLY", "ANNUAL PACE"),
        R("$100", "$1,200"),
        R(),
        R("UPCOMING CALENDAR", "", "", "", "", "", "", "", "", "NEXT 30 DAYS"),
        R("Name", "Amount", "Due date", "Days", "Type", "Status", "Paid", "30-day note", "", "Date", "Day", "Bill", "Amount"),
        R("Music streaming", "$11.99", "12/18/2026", "9", "Subscription", "Active", "FALSE", "", "", "Dec 11", "Fri", "Student loan", "$83.89"),
        R("Student loan", "$83.89", "12/11/2026", "2", "Loan", "Active", "FALSE"),
        R("Rent", "$900.00", "1/1/2027", "23", "Housing", "Active", "FALSE"),
        R("Internet", "$50.00", "12/3/2026", "-6", "Utility", "Active", "TRUE"),
        R("Old gym", "$25.00", "12/5/2026", "-4", "Subscription", "Inactive", "FALSE"),
        R("Car insurance", "$98.00", "2/1/2027", "54", "Insurance", "Active", "FALSE"),
    ];

    public static IReadOnlyList<IReadOnlyList<string>> NetWorth { get; } =
    [
        R("Net Worth History"),
        R(),
        R("NET WORTH", "", "ASSETS"),
        R("$10,000", "", "$15,000"),
        R(),
        R("MONTHLY SNAPSHOTS"),
        R("Month", "Assets", "Liabilities", "Net worth", "Monthly change", "Change %", "Notes"),
        R("Oct 2026", "$14,000.00", "$6,000.00", "$8,000.00", "", "", ""),
        R("Nov 2026", "$15,100.00", "$5,600.00", "$9,500.00", "$1,500.00", "18.8%", "Month-end close."),
        R("Dec 2026"),
    ];

    public static IReadOnlyList<IReadOnlyList<string>> Review { get; } =
    [
        R("Financial Review & Follow-ups"),
        R(),
        R("NEEDS INPUT", "", "MONITORING"),
        R("1", "", "1"),
        R(),
        R("Item", "Amount / status", "Current treatment", "Next action", "Open detail", "Status"),
        R("Reimbursement from a friend", "$30.00", "Counted as groceries.", "Confirm which purchase it covers.", "View", "Needs input"),
        R("Retirement contribution", "", "Waiting for the statement.", "Check next statement.", "View", "Monitoring"),
        R("Old check", "$100.00", "Cleared.", "None.", "View", "Resolved"),
    ];

    public static IReadOnlyList<IReadOnlyList<string>> Rules { get; } =
    [
        R("Categorization Rules", "Match field", "Suggested type", "PCC category", "Need / Want", "Budget section", "Recurring", "Confidence", "Notes"),
        R("CARD CO AUTOPAY", "Description / merchant", "Transfer", "", "", "Excluded", "No", "High", "Card repayment."),
        R("Sunoco", "Merchant", "Expense", "Gas", "Need", "Essential", "No", "High", "Fuel."),
        R("STEAM", "Merchant", "Expense", "Entertainment & hobbies", "Want", "Discretionary", "No", "Medium", "Games."),
        R("STEAM PURCHASE", "Merchant", "Expense", "Video games", "Want", "Discretionary", "No", "High", "More specific."),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Tabs { get; } =
        new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>
        {
            ["Transactions"] = Transactions,
            ["Accounts & Goals"] = Accounts,
            ["Recurring Bills"] = Bills,
            ["Net Worth History"] = NetWorth,
            ["Review Inbox"] = Review,
            ["Categorization Rules"] = Rules,
        };
}
