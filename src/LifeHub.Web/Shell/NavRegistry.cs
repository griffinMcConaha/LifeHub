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

    public static readonly NavItem Overview = new("Home", "/", Icons.Material.Rounded.SpaceDashboard, Keywords: "home overview dashboard today");
    public static readonly NavItem FinanceDashboard = new("Dashboard", "/finance", Icons.Material.Rounded.Insights, FinanceModule, Keywords: "net worth accounts to review spending");
    public static readonly NavItem FinanceTransactions = new("Transactions", "/finance/transactions", Icons.Material.Rounded.ReceiptLong, FinanceModule, Keywords: "spending search purchases");
    public static readonly NavItem FinanceSpending = new("Spending", "/finance/spending", Icons.Material.Rounded.QueryStats, FinanceModule, Keywords: "usual compare category savings rate unusual charges");
    public static readonly NavItem FinanceCashFlow = new("Cash flow", "/finance/cashflow", Icons.Material.Rounded.ShowChart, FinanceModule, Keywords: "forecast balance checking low payday");
    public static readonly NavItem FinanceRecurring = new("Recurring", "/finance/recurring", Icons.Material.Rounded.EventRepeat, FinanceModule, Keywords: "bills subscriptions due paid");
    public static readonly NavItem FinanceReview = new("Money review", "/finance/review", Icons.Material.Rounded.FactCheck, FinanceModule, Keywords: "next actions review savings goals runway balances");

    public static readonly NavItem Finance = new("Finance", "/finance", Icons.Material.Rounded.AccountBalanceWallet, FinanceModule,
        [FinanceDashboard, FinanceTransactions, FinanceSpending, FinanceCashFlow, FinanceRecurring, FinanceReview], "money budget");
    public static readonly NavItem LifeOsToday = new("Today", "/lifeos", Icons.Material.Rounded.Today, LifeOsModule, Keywords: "tasks plan capacity check-in");
    public static readonly NavItem LifeOsWeek = new("Week", "/lifeos/week", Icons.Material.Rounded.CalendarViewWeek, LifeOsModule, Keywords: "schedule plan week days repeat routine gym");
    public static readonly NavItem LifeOsTimeline = new("Timeline", "/lifeos/timeline", Icons.Material.Rounded.Schedule, LifeOsModule, Keywords: "schedule blocks day");
    public static readonly NavItem LifeOsBoard = new("Board", "/lifeos/board", Icons.Material.Rounded.ViewKanban, LifeOsModule, Keywords: "tasks kanban in progress");
    public static readonly NavItem LifeOsTasks = new("Tasks", "/lifeos/tasks", Icons.Material.Rounded.Checklist, LifeOsModule,
        [LifeOsBoard], "inbox lists capture organize tasks") { AlsoUnder = ["/lifeos/board"] };
    public static readonly NavItem LifeOsHabits = new("Habits", "/lifeos/habits", Icons.Material.Rounded.Repeat, LifeOsModule, Keywords: "routines rates");
    public static readonly NavItem LifeOsGoals = new("Goals", "/lifeos/goals", Icons.Material.Rounded.Flag, LifeOsModule, Keywords: "projects milestones steps");
    public static readonly NavItem LifeOsReview = new("Weekly review", "/lifeos/review", Icons.Material.Rounded.EventNote, LifeOsModule, Keywords: "week slipped top three");
    public static readonly NavItem LifeOsHome = new("Home care", "/lifeos/home", Icons.Material.Rounded.Home, LifeOsModule, Keywords: "apartment rooms chores storage reset recurring household");
    public static readonly NavItem LifeOsLabs = new("Debugging labs", "/lifeos/study/labs", Icons.Material.Rounded.BugReport, LifeOsModule, Keywords: "embedded uart buffer freertos timer debugging simulator practice");
    public static readonly NavItem LifeOsHealth = new("Health trends", "/lifeos/health", Icons.Material.Rounded.MonitorHeart, LifeOsModule, Keywords: "sleep movement health heart rate hrv energy mood trends");
    public static readonly NavItem LifeOsPeople = new("People", "/lifeos/people", Icons.Material.Rounded.People, LifeOsModule, Keywords: "waiting on connections keep in touch follow up");
    public static readonly NavItem LifeOsJournal = new("Journal", "/lifeos/journal", Icons.Material.Rounded.MenuBook, LifeOsModule, Keywords: "decision log work wins brag");
    public static readonly NavItem LifeOsStudy = new("Study", "/lifeos/study", Icons.Material.Rounded.School, LifeOsModule, Keywords: "flashcards cards spaced repetition learn quiz daily skill embedded progress");

    public static readonly NavItem LifeOs = new("LifeOS", "/lifeos", Icons.Material.Rounded.TaskAlt, LifeOsModule,
        [LifeOsToday, LifeOsTasks, LifeOsWeek, LifeOsTimeline, LifeOsHabits, LifeOsGoals, LifeOsHome, LifeOsLabs, LifeOsHealth, LifeOsReview, LifeOsPeople, LifeOsJournal, LifeOsStudy], "tasks habits");

    public static readonly NavItem MediaLibrary = new("Library", "/media", Icons.Material.Rounded.LibraryMusic, MediaModule, Keywords: "records vinyl collection albums")
    {
        AlsoUnder = ["/media/item"],
    };
    public static readonly NavItem MediaDiscover = new("Discover", "/media/discover", Icons.Material.Rounded.Explore, MediaModule, Keywords: "rediscover quiet unplayed musicbrainz more by artist recommend");
    public static readonly NavItem MediaStats = new("Stats", "/media/stats", Icons.Material.Rounded.BarChart, MediaModule, Keywords: "statistics most played genres decades labels counts");
    public static readonly NavItem MediaShelves = new("Shelf map", "/media/shelves", Icons.Material.Rounded.ViewColumn, MediaModule, Keywords: "shelf map labels dividers print where filed location");
    public static readonly NavItem MediaStreaming = new("Spotify & Steam", "/media/streaming", Icons.Material.Rounded.Headphones, MediaModule, Keywords: "spotify steam streaming listening top artists tracks playtime games hours buy next");
    public static readonly NavItem MediaLoans = new("Lent out", "/media/loans", Icons.Material.Rounded.Handshake, MediaModule, Keywords: "loan lend lent borrowed borrow who has my records return back");
    public static readonly NavItem MediaWishlist = new("Wishlist", "/media/wishlist", Icons.Material.Rounded.FavoriteBorder, MediaModule, Keywords: "want buy");
    public static readonly NavItem MediaPriceWatch = new("Price watch", "/media/price-watch", Icons.Material.Rounded.TrendingDown, MediaModule, Keywords: "price drop deal alert target cheaper lego steam switch games ebay discogs");
    public static readonly NavItem MediaMatchLater = new("Match later", "/media/match-later", Icons.Material.Rounded.PendingActions, MediaModule, Keywords: "queue unmatched");
    public static readonly NavItem MediaBulkAdd = new("Bulk add", "/media/bulk", Icons.Material.Rounded.LibraryAdd, MediaModule,
    [
        new("Import from Discogs", "/media/bulk/discogs", Icons.Material.Rounded.CloudDownload, MediaModule),
        new("Paste a list", "/media/bulk/paste", Icons.Material.Rounded.ContentPaste, MediaModule),
        new("Shelf session", "/media/bulk/shelf", Icons.Material.Rounded.QrCodeScanner, MediaModule),
    ], "import discogs shelf session paste list");
    public static readonly NavItem MediaAdd = new("Add a record", "/media/add", Icons.Material.Rounded.AddCircleOutline, MediaModule, Keywords: "add scan barcode new record find search photo");
    public static readonly NavItem MediaPlayed = new("Log a play", "/media/played", Icons.Material.Rounded.PlayCircleOutline, MediaModule, Keywords: "played this turntable spin now playing listen")
    {
        AlsoUnder = ["/media/tap"],
    };
    public static readonly NavItem MediaTags = new("NFC tags", "/media/tags", Icons.Material.Rounded.Nfc, MediaModule, Keywords: "nfc sticker tag tap turntable sleeve shelf collection");

    public static readonly NavItem MediaVault = new("MediaVault", "/media", Icons.Material.Rounded.Album, MediaModule,
        [MediaLibrary, MediaDiscover, MediaStats, MediaStreaming, MediaShelves, MediaLoans, MediaWishlist, MediaPriceWatch, MediaMatchLater, MediaBulkAdd, MediaAdd, MediaPlayed, MediaTags], "music vinyl");

    public static readonly NavItem Calendar = new("Calendar", "/calendar", Icons.Material.Rounded.CalendarMonth);
    public static readonly NavItem Cavs = new("Cavs", "/cavs", Icons.Material.Rounded.SportsBasketball, Keywords: "cavaliers basketball games tickets season plan exchange seatgeek member events");
    public static readonly NavItem ClosetPieces = new("Pieces", "/closet", Icons.Material.Rounded.Checkroom, Keywords: "clothes shirt pants shoes size scan photo");
    public static readonly NavItem ClosetWear = new("Outfits", "/closet/wear", Icons.Material.Rounded.WbSunny, Keywords: "what to wear outfit ideas today tomorrow weather dress");
    public static readonly NavItem ClosetGaps = new("Gaps", "/closet/gaps", Icons.Material.Rounded.Rule, Keywords: "closet missing need sizes");
    public static readonly NavItem Closet = new("Closet", "/closet", Icons.Material.Rounded.Checkroom,
        Children: [ClosetPieces, ClosetWear, ClosetGaps], Keywords: "clothes clothing wardrobe");
    public static readonly NavItem InsightsOverview = new("Overview", "/insights", Icons.Material.Rounded.AutoGraph, Keywords: "patterns trends stats");
    public static readonly NavItem InsightsReminders = new("Reminders", "/insights/reminders", Icons.Material.Rounded.NotificationsActive, Keywords: "remind alarm nudge repeat snooze");
    public static readonly NavItem InsightsAsk = new("Ask", "/insights/ask", Icons.Material.Rounded.QuestionAnswer, Keywords: "question assistant ai search chat how much");
    public static readonly NavItem InsightsWeek = new("Sunday review", "/insights/week", Icons.Material.Rounded.EventRepeat, Keywords: "weekly week review recap summary sleep gym exercise learned records sunday");
    public static readonly NavItem InsightsYear = new("Year in review", "/insights/year", Icons.Material.Rounded.CalendarMonth, Keywords: "annual recap wrapped summary review year");
    public static readonly NavItem InsightsRoundup = new("Hobby roundup", "/insights/roundup", Icons.Material.Rounded.Newspaper, Keywords: "news feeds rss hobbies music lego nintendo games cavs books stories");
    public static readonly NavItem Insights = new("Insights", "/insights", Icons.Material.Rounded.Insights,
        Children: [InsightsOverview, InsightsReminders, InsightsAsk, InsightsWeek, InsightsYear, InsightsRoundup], Keywords: "stats reminders");
    public static readonly NavItem Settings = new("Settings", "/settings", Icons.Material.Rounded.Settings,
        Children: [.. SettingsSections.All.Select(s => new NavItem(s.Title, s.Href, s.Icon, Keywords: s.Keywords))], Keywords: "backup export discogs token sign out");

    /// <summary>
    /// MediaVault's tab row: the pages for browsing the collection, in sidebar order. The pages that add to it
    /// (Add a record, Bulk add, Log a play, NFC tags, Match later) are buttons and sidebar rows instead, so the
    /// row stays short enough to read at a glance (decision 063).
    /// </summary>
    public static IReadOnlyList<NavItem> MediaTabs { get; } =
        [MediaLibrary, MediaDiscover, MediaStats, MediaStreaming, MediaShelves, MediaLoans, MediaWishlist];

    /// <summary>The tab row a page frame shows under a section's pages. Settings and single pages have none.</summary>
    public static IReadOnlyList<NavItem> TabsFor(NavItem section) =>
        section == MediaVault ? MediaTabs
        : section == Settings ? []
        : section.Children;

    /// <summary>The section (top-level destination) a path belongs to, or null for pages outside the menus.</summary>
    public static NavItem? SectionFor(string relativePath) => TrailFor(relativePath) is [var top, ..] ? top : null;

    public static IReadOnlyList<NavItem> Modules { get; } = [Overview, Finance, LifeOs, MediaVault];
    public static IReadOnlyList<NavItem> Tools { get; } = [Calendar, Closet, Cavs, Insights, Settings];

    /// <summary>
    /// The phone's tab bar, left to right. Quick add sits after the first <see cref="PhoneTabsBeforeQuickAdd"/>,
    /// in the middle (decision 071). More is a button in the top bar.
    /// </summary>
    public static IReadOnlyList<PhoneTab> PhoneTabs { get; } =
    [
        new(Overview, "Home", Icons.Material.Rounded.Home),
        new(LifeOs, "LifeOS", LifeOs.Icon),
        new(MediaVault, "Media", MediaVault.Icon),
        new(Finance, "Finance", Finance.Icon),
    ];

    public const int PhoneTabsBeforeQuickAdd = 2;

    /// <summary>The big buttons at the top of the phone's More sheet: everything that has no tab of its own.</summary>
    public static IReadOnlyList<NavItem> MoreShortcuts { get; } =
        [.. Modules.Concat(Tools).Where(top => PhoneTabs.All(t => t.Item != top))];

    /// <summary>
    /// The lists in the More sheet: every section with sub-pages, tools first. Settings is left out because its
    /// own page is the list of its sections, a tap from its big button at the top of the sheet.
    /// </summary>
    public static IReadOnlyList<NavItem> MoreGroups { get; } =
        [.. Tools.Concat(Modules).Where(top => top.Children.Count > 0 && top != Settings)];

    /// <summary>Whether a phone tab is the one for this path. More is current when none is.</summary>
    public static bool IsPhoneTabActive(PhoneTab tab, string relativePath) => IsActive(tab.Item, relativePath);

    public static bool IsMoreActive(string relativePath) => !PhoneTabs.Any(t => IsPhoneTabActive(t, relativePath));

    /// <summary>Returns the module key for a path, used for [data-module] on the content root.</summary>
    public static string? ModuleFor(string relativePath)
    {
        var path = Normalize(relativePath);
        if (IsUnder(path, "/media")) return MediaModule;
        if (IsUnder(path, "/finance")) return FinanceModule;
        if (IsUnder(path, "/lifeos")) return LifeOsModule;
        return null;
    }

    /// <summary>
    /// Breadcrumb trail for a path: the section, then each sub-page the path is on, deepest last.
    /// A record page (/media/item/…) ends at Library, the page it belongs to.
    /// </summary>
    public static IReadOnlyList<NavItem> TrailFor(string relativePath)
    {
        var path = Normalize(relativePath);
        foreach (var top in Modules.Concat(Tools))
        {
            if (!Owns(top, path)) continue;
            var trail = new List<NavItem> { top };
            var parent = top;
            while (ChildFor(parent, path) is { } child)
            {
                trail.Add(child);
                parent = child;
            }
            return trail;
        }
        return [];
    }

    /// <summary>
    /// Whether <paramref name="child"/> is the current sub-page of <paramref name="parent"/>. A child that shares
    /// its parent's address (Library under MediaVault, Today under LifeOS) is current only there and on its own
    /// deep links, not on every page below the parent.
    /// </summary>
    public static bool IsChildActive(NavItem parent, NavItem child, string relativePath) =>
        ChildFor(parent, Normalize(relativePath)) is { } current
            ? current == child
            : child.Href == parent.Href && Owns(parent, Normalize(relativePath)) && IsExact(child, Normalize(relativePath));

    public static bool IsActive(NavItem item, string relativePath, bool exact = false)
    {
        var path = Normalize(relativePath);
        if (item.Href == "/") return path == "/";
        return exact ? IsExact(item, path) : Owns(item, path);
    }

    /// <summary>The deepest-matching child of <paramref name="parent"/> for a path, other than one at the parent's own address.</summary>
    private static NavItem? ChildFor(NavItem parent, string path) =>
        parent.Children
            .Select(c => (Child: c, Length: MatchLength(c, path, excluding: parent.Href)))
            .Where(m => m.Length > 0)
            .OrderByDescending(m => m.Length)
            .Select(m => m.Child)
            .FirstOrDefault();

    /// <summary>How long the prefix of the item that matches the path is; 0 when none does.</summary>
    private static int MatchLength(NavItem item, string path, string? excluding = null) =>
        item.AlsoUnder.Prepend(item.Href)
            .Where(prefix => prefix != excluding && (prefix == "/" ? path == "/" : IsUnder(path, prefix)))
            .Select(prefix => prefix.Length)
            .DefaultIfEmpty(0)
            .Max();

    private static bool Owns(NavItem item, string path) => MatchLength(item, path) > 0;

    private static bool IsExact(NavItem item, string path) =>
        path.Equals(item.Href, StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string relativePath) => "/" + relativePath.Split('?', '#')[0].Trim('/');

    private static bool IsUnder(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
