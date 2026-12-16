using MudBlazor;

namespace LifeHub.Web.Shell;

/// <summary>
/// The single source of navigation. The sidebar, the phone tab bar, breadcrumbs and the
/// command palette all read from here, so every palette command also exists in a visible menu.
/// </summary>
public static class NavRegistry
{
    public const string MediaModule = "media";
    public const string FinanceModule = "finance";
    public const string LifeOsModule = "lifeos";

    public static readonly NavItem Overview = new("Overview", "/", Icons.Material.Rounded.SpaceDashboard, Keywords: "home dashboard");
    public static readonly NavItem FinanceDashboard = new("Dashboard", "/finance", Icons.Material.Rounded.Insights, FinanceModule, Keywords: "net worth accounts to review spending");
    public static readonly NavItem FinanceTransactions = new("Transactions", "/finance/transactions", Icons.Material.Rounded.ReceiptLong, FinanceModule, Keywords: "spending search purchases");
    public static readonly NavItem FinanceSpending = new("Spending", "/finance/spending", Icons.Material.Rounded.QueryStats, FinanceModule, Keywords: "usual compare category savings rate unusual charges");
    public static readonly NavItem FinanceCashFlow = new("Cash flow", "/finance/cashflow", Icons.Material.Rounded.ShowChart, FinanceModule, Keywords: "forecast balance checking low payday");
    public static readonly NavItem FinanceRecurring = new("Recurring", "/finance/recurring", Icons.Material.Rounded.EventRepeat, FinanceModule, Keywords: "bills subscriptions due paid");

    public static readonly NavItem Finance = new("Finance", "/finance", Icons.Material.Rounded.AccountBalanceWallet, FinanceModule,
        [FinanceDashboard, FinanceTransactions, FinanceSpending, FinanceCashFlow, FinanceRecurring], "money budget");
    public static readonly NavItem LifeOsToday = new("Today", "/lifeos", Icons.Material.Rounded.Today, LifeOsModule, Keywords: "tasks plan capacity check-in");
    public static readonly NavItem LifeOsWeek = new("Week", "/lifeos/week", Icons.Material.Rounded.CalendarViewWeek, LifeOsModule, Keywords: "schedule plan week days repeat routine gym");
    public static readonly NavItem LifeOsTimeline = new("Timeline", "/lifeos/timeline", Icons.Material.Rounded.Schedule, LifeOsModule, Keywords: "schedule blocks day");
    public static readonly NavItem LifeOsBoard = new("Board", "/lifeos/board", Icons.Material.Rounded.ViewKanban, LifeOsModule, Keywords: "tasks kanban in progress");
    public static readonly NavItem LifeOsHabits = new("Habits", "/lifeos/habits", Icons.Material.Rounded.Repeat, LifeOsModule, Keywords: "routines rates");
    public static readonly NavItem LifeOsGoals = new("Goals", "/lifeos/goals", Icons.Material.Rounded.Flag, LifeOsModule, Keywords: "projects milestones steps");
    public static readonly NavItem LifeOsReview = new("Weekly review", "/lifeos/review", Icons.Material.Rounded.EventNote, LifeOsModule, Keywords: "week slipped top three");
    public static readonly NavItem LifeOsPeople = new("People", "/lifeos/people", Icons.Material.Rounded.People, LifeOsModule, Keywords: "waiting on connections keep in touch follow up");
    public static readonly NavItem LifeOsJournal = new("Journal", "/lifeos/journal", Icons.Material.Rounded.MenuBook, LifeOsModule, Keywords: "decision log work wins brag");
    public static readonly NavItem LifeOsStudy = new("Study", "/lifeos/study", Icons.Material.Rounded.School, LifeOsModule, Keywords: "flashcards cards spaced repetition");

    public static readonly NavItem LifeOs = new("LifeOS", "/lifeos", Icons.Material.Rounded.TaskAlt, LifeOsModule,
        [LifeOsToday, LifeOsWeek, LifeOsTimeline, LifeOsBoard, LifeOsHabits, LifeOsGoals, LifeOsReview, LifeOsPeople, LifeOsJournal, LifeOsStudy], "tasks habits");

    public static readonly NavItem MediaLibrary = new("Library", "/media", Icons.Material.Rounded.LibraryMusic, MediaModule, Keywords: "records vinyl collection albums");
    public static readonly NavItem MediaDiscover = new("Discover", "/media/discover", Icons.Material.Rounded.Explore, MediaModule, Keywords: "rediscover quiet unplayed musicbrainz more by artist recommend");
    public static readonly NavItem MediaStats = new("Stats", "/media/stats", Icons.Material.Rounded.BarChart, MediaModule, Keywords: "statistics most played genres decades labels counts");
    public static readonly NavItem MediaShelves = new("Shelf map", "/media/shelves", Icons.Material.Rounded.ViewColumn, MediaModule, Keywords: "shelf map labels dividers print where filed location");
    public static readonly NavItem MediaStreaming = new("Spotify & Steam", "/media/streaming", Icons.Material.Rounded.Headphones, MediaModule, Keywords: "spotify steam streaming listening top artists tracks playtime games hours buy next");
    public static readonly NavItem MediaLoans = new("Lent out", "/media/loans", Icons.Material.Rounded.Handshake, MediaModule, Keywords: "loan lend lent borrowed borrow who has my records return back");
    public static readonly NavItem MediaWishlist = new("Wishlist", "/media/wishlist", Icons.Material.Rounded.FavoriteBorder, MediaModule, Keywords: "want buy");
    public static readonly NavItem MediaMatchLater = new("Match later", "/media/match-later", Icons.Material.Rounded.PendingActions, MediaModule, Keywords: "queue unmatched");
    public static readonly NavItem MediaBulkAdd = new("Bulk add", "/media/bulk", Icons.Material.Rounded.LibraryAdd, MediaModule, Keywords: "import discogs shelf session paste list");
    public static readonly NavItem MediaAdd = new("Add", "/media/add", Icons.Material.Rounded.AddCircleOutline, MediaModule, Keywords: "scan barcode new record");

    public static readonly NavItem MediaVault = new("MediaVault", "/media", Icons.Material.Rounded.Album, MediaModule,
        [MediaLibrary, MediaDiscover, MediaStats, MediaStreaming, MediaShelves, MediaLoans, MediaWishlist, MediaMatchLater, MediaBulkAdd, MediaAdd], "music vinyl");

    public static readonly NavItem Calendar = new("Calendar", "/calendar", Icons.Material.Rounded.CalendarMonth);
    public static readonly NavItem InsightsOverview = new("Overview", "/insights", Icons.Material.Rounded.AutoGraph, Keywords: "patterns trends stats");
    public static readonly NavItem InsightsReminders = new("Reminders", "/insights/reminders", Icons.Material.Rounded.NotificationsActive, Keywords: "remind alarm nudge repeat snooze");
    public static readonly NavItem InsightsAsk = new("Ask", "/insights/ask", Icons.Material.Rounded.QuestionAnswer, Keywords: "question assistant ai search chat how much");
    public static readonly NavItem InsightsYear = new("Year in review", "/insights/year", Icons.Material.Rounded.CalendarMonth, Keywords: "annual recap wrapped summary review year");
    public static readonly NavItem Insights = new("Insights", "/insights", Icons.Material.Rounded.Insights,
        Children: [InsightsOverview, InsightsReminders, InsightsAsk, InsightsYear], Keywords: "stats reminders");
    public static readonly NavItem Settings = new("Settings", "/settings", Icons.Material.Rounded.Settings,
        Children: [.. SettingsSections.All.Select(s => new NavItem(s.Title, s.Href, s.Icon, Keywords: s.Keywords))], Keywords: "backup export discogs token sign out");

    public static IReadOnlyList<NavItem> Modules { get; } = [Overview, Finance, LifeOs, MediaVault];
    public static IReadOnlyList<NavItem> Tools { get; } = [Calendar, Insights, Settings];

    /// <summary>Returns the module key for a path, used for [data-module] on the content root.</summary>
    public static string? ModuleFor(string relativePath)
    {
        var path = "/" + relativePath.Split('?', '#')[0].Trim('/');
        if (IsUnder(path, "/media")) return MediaModule;
        if (IsUnder(path, "/finance")) return FinanceModule;
        if (IsUnder(path, "/lifeos")) return LifeOsModule;
        return null;
    }

    /// <summary>Breadcrumb trail for a path: module, then sub-page when there is one.</summary>
    public static IReadOnlyList<NavItem> TrailFor(string relativePath)
    {
        var path = "/" + relativePath.Split('?', '#')[0].Trim('/');
        foreach (var top in Modules.Concat(Tools))
        {
            if (top.Href == "/" ? path == "/" : IsUnder(path, top.Href))
            {
                var child = top.Children
                    .Where(c => c.Href != top.Href && IsUnder(path, c.Href))
                    .OrderByDescending(c => c.Href.Length)
                    .FirstOrDefault();
                return child is null ? [top] : [top, child];
            }
        }
        return [];
    }

    public static bool IsActive(NavItem item, string relativePath, bool exact = false)
    {
        var path = "/" + relativePath.Split('?', '#')[0].Trim('/');
        if (item.Href == "/") return path == "/";
        return exact ? path == item.Href : IsUnder(path, item.Href);
    }

    private static bool IsUnder(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
