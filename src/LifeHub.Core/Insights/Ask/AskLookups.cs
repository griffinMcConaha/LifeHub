using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LifeHub.Core.Insights.Ask;

/// <summary>
/// The rules for stores, accounts, the collection and the calendar (decision 057), kept apart from
/// <see cref="AskRules"/>, which decides the order they are tried in.
/// </summary>
public static partial class AskLookups
{
    private const string Until = @"(?=\s+(?:this|last|next|in|on|during|since|over|so|than|vs\.?|versus|compared|do|did|that|are|have|lately|recently|today|yesterday)\b|[?.!,;]|$)";

    // ---------- stores ----------

    [GeneratedRegex(@"\b(?:at|from)\s+(?:the\s+|my\s+)?(?<what>[^?.!,;]+?)" + Until, RegexOptions.IgnoreCase)]
    private static partial Regex AtStore();

    [GeneratedRegex(@"\b(?:on|for|to|towards?)\s+(?:the\s+|my\s+|an?\s+|some\s+)?(?<what>[^?.!,;]+?)" + Until, RegexOptions.IgnoreCase)]
    private static partial Regex OnThing();

    [GeneratedRegex(@"^(?:all|home|once|least|most|work|night|average|everything|anything|stuff|things|it|that|them|total|me|us|far|date|much|money|spend|pay|save|(?:this|last|next)\b.*|a\s+(?:week|month|year|day).*|each.*|every.*|(?:the\s+)?(?:week|month|year|day|moment))$", RegexOptions.IgnoreCase)]
    private static partial Regex NotAThing();

    /// <summary>
    /// The store a spending question names, or the thing it couldn't be matched to. "At Costco" is a
    /// store whether or not there are purchases there; "on coffee" is one only if a purchase says so.
    /// </summary>
    public static (string? Merchant, string? Unmatched) Store(string question, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var q = AskDates.StripWhen(question, context.Today);
        if (Thing(AtStore().Match(q)) is { } at)
        {
            var category = AskRules.MatchCategory(at, context.Categories);
            if (category is null || IsKnownStore(at, context)) return (Named(at), null);
            return (null, null);
        }
        if (Thing(OnThing().Match(q)) is { } on)
        {
            if (AskRules.MatchCategory(on, context.Categories) is not null) return (null, null);
            return IsKnownStore(on, context) ? (Named(on), null) : (null, on);
        }
        return (null, null);
    }

    private static string? Thing(Match m) =>
        m.Success && m.Groups["what"].Value.Trim() is { Length: > 1 } t && !NotAThing().IsMatch(t) ? t : null;

    /// <summary>"costco" reads as "Costco"; anything typed with capitals is kept.</summary>
    private static string Named(string name) =>
        name.Any(char.IsUpper) ? name : CultureInfo.GetCultureInfo("en-US").TextInfo.ToTitleCase(name);

    private static bool IsKnownStore(string name, AskContext context) => context.MerchantNames.Any(d => IsAt(d, name));

    /// <summary>
    /// Whether a transaction's description is from this store. Spaces, case and punctuation don't
    /// count ("Trader Joe's" is "TRADER JOE S #552"); short names must be whole words, so "gap"
    /// doesn't find "SINGAPORE".
    /// </summary>
    public static bool IsAt(string description, string store)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(store);
        var want = Squash(store, spaced: false);
        if (want.Length == 0) return false;
        return want.Length >= 5
            ? Squash(description, spaced: false).Contains(want, StringComparison.Ordinal)
            : $" {Squash(description, spaced: true)} ".Contains($" {Squash(store, spaced: true)} ", StringComparison.Ordinal);
    }

    private static string Squash(string s, bool spaced)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (spaced && ch is not ('\'' or '’') && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    // ---------- accounts, income, recurring charges ----------

    [GeneratedRegex(@"\bbalances?\b|\bhow\s+much\s+(?:cash|money)\s+(?:do\s+i\s+have|have\s+i\s+got|is\s+(?:there\s+)?in)\b|\bcash\s+on\s+hand\b|\bdo\s+i\s+owe\b|\bi\s+owe\b|\bdebts?\b|\bmy\s+accounts\b", RegexOptions.IgnoreCase)]
    private static partial Regex BalanceWords();

    [GeneratedRegex(@"\b(?:how\s+much|what(?:'s|\s+is))\b.*\b(?:in|on)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HowMuchIn();

    [GeneratedRegex(@"\bspen[dt]\b|\bspending\b|\bput\b|\bsaved?\b|\bpaid\b|\bcost\b", RegexOptions.IgnoreCase)]
    private static partial Regex MovedMoney();

    [GeneratedRegex(@"\bhow\s+much\b.*\b(?:make|made|earn(?:ed)?|bring\s+in|brought\s+in)\b|\bincome\b|\bpaychecks?\b|\bgot\s+paid\b|\bearnings\b", RegexOptions.IgnoreCase)]
    private static partial Regex IncomeWords();

    [GeneratedRegex(@"\bsubscriptions?\b|\brecurring\b", RegexOptions.IgnoreCase)]
    private static partial Regex RecurringWords();

    [GeneratedRegex(@"\bspen[dt]\b|\bspending\b", RegexOptions.IgnoreCase)]
    private static partial Regex SpentWords();

    public static bool IsIncome(string q) => IncomeWords().IsMatch(q);
    public static bool IsRecurring(string q) => RecurringWords().IsMatch(q) && !SpentWords().IsMatch(q);

    /// <summary>A balance question, with the account or kind of account it names; null when it isn't one.</summary>
    public static AskRequest? Accounts(string q, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (MovedMoney().IsMatch(q)) return null;
        var name = MatchAccount(q, context.AccountNames);
        if (BalanceWords().IsMatch(q) || name is not null && HowMuchIn().IsMatch(q)) return new(AskTool.Accounts, Name: name);
        return null;
    }

    /// <summary>The account named, or the kind: one of the groups on the Finance dashboard, "checking", "savings" or "debts".</summary>
    public static string? MatchAccount(string question, IReadOnlyList<string> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var q = question.ToLowerInvariant();
        bool Has(string pattern) => Regex.IsMatch(q, $@"\b(?:{pattern})\b");
        if (accounts.Where(a => a.Length > 2 && Regex.IsMatch(q, $@"(?<!\w){Regex.Escape(a.ToLowerInvariant())}(?!\w)")).MaxBy(a => a.Length) is { } whole) return whole;
        // A word only one account has ("roth", "brokerage") names that account.
        var words = Regex.Matches(q, "[a-z]{4,}").Select(m => m.Value).Where(w => !KindWords.Contains(w)).ToHashSet();
        var hits = accounts.Where(a => Regex.Matches(a.ToLowerInvariant(), "[a-z]{4,}").Any(m => words.Contains(m.Value))).ToList();
        if (hits.Count == 1) return hits[0];
        return Has("checking") ? "checking" : Has("savings?") ? "savings" : Has("credit cards?|cards?") ? "credit cards" : Has("loans?") ? "loans"
            : Has("invest(?:ments?|ed|ing)?|retirement") ? "investing" : Has("owe|debts?") ? "debts" : Has("cash|money") ? "cash" : null;
    }

    private static readonly string[] KindWords = ["card", "cards", "credit", "loan", "loans", "savings", "saving", "checking", "account", "accounts", "bank", "cash", "money", "much", "have", "owe", "balance", "what", "with"];

    // ---------- the collection ----------

    [GeneratedRegex(@"\b(?:records?|vinyls?|lps?|albums?|cds?|cassettes?|tapes?|games?|books?|movies?|films?|dvds?|blu-?rays?|discs?|collection|library)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ItemWords();

    [GeneratedRegex(@"\bplay(?:s|ed|ing)?\b|\blisten(?:s|ed|ing)?\b|\bheard\b|\bspun\b|\bspin(?:s|ning)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlayVerbs();

    [GeneratedRegex(@"\bworth\b|\bvalue[ds]?\b|\bvaluable\b", RegexOptions.IgnoreCase)]
    private static partial Regex ValueWords();

    [GeneratedRegex(@"\bmost\s+(?:valuable|expensive)\b|\bworth\s+the\s+most\b|\bpriciest\b", RegexOptions.IgnoreCase)]
    private static partial Regex MostValuableWords();

    [GeneratedRegex(@"\bungraded\b|\bneeds?\s+(?:a\s+)?grad(?:ing|e|es)\b|\bneed\s+to\s+(?:be\s+)?graded?\b|\b(?:no|without\s+a?)\s*grades?\b|\bleft\s+to\s+grade\b", RegexOptions.IgnoreCase)]
    private static partial Regex GradingWords();

    [GeneratedRegex(@"\bunplayed\b|\b(?:never|haven['’]?t|have\s+not|not)\b.*\b(?:play(?:ed)?|listen(?:ed)?|heard|spun)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotPlayedWords();

    [GeneratedRegex(@"\b(?:in\s+a\s+while|lately|recently|in\s+ages|for\s+a\s+while)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Lately();

    [GeneratedRegex(@"\b(?:add(?:ed)?|bought|buy|got|newest|latest|new)\b|\blast\s+(?:record|album|cd|cassette|game|book|movie|thing)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AddedWords();

    [GeneratedRegex(@"\b(?:own|have|got|there\s+in\s+my|in\s+my)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OwnWords();

    [GeneratedRegex(@"\b(?:do\s+i\s+(?:already\s+)?(?<verb>own|have)|have\s+i\s+(?:already\s+)?got|is)\s+(?:a\s+copy\s+of\s+|any(?:thing)?\s+(?:by\s+)?|the\s+album\s+)?(?<what>[^?!]+?)(?:\s+(?<on>on\s+(?:vinyl|cd|cassette|tape|record|dvd|blu-?ray)|already|yet|(?<inmy>in\s+my\s+(?:collection|library))))*\s*[?!.]*$", RegexOptions.IgnoreCase)]
    private static partial Regex DoIOwn();

    /// <summary>"How many books have I read" is about a goal, not the shelf.</summary>
    [GeneratedRegex(@"\b(?:read|watch(?:ed)?|finish(?:ed)?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReadOrWatched();

    [GeneratedRegex(@"\bby\s+(?<artist>[^?.!,;]+?)" + Until, RegexOptions.IgnoreCase)]
    private static partial Regex ByArtist();

    /// <summary>A question about what's owned rather than what's been played; null when it isn't one.</summary>
    public static AskRequest? Collection(string q, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (SpentWords().IsMatch(q) || ReadOrWatched().IsMatch(q) || ListWords().IsMatch(q)) return null;
        var item = ItemWords().IsMatch(q);
        var kind = KindOf(q);
        var genre = MatchGenre(q, context.GenreNames);
        var artist = AskRules.MatchArtist(q, context.Artists);
        var range = AskDates.Range(q, context.Today);

        AskRequest Of(AskCollectionFact fact, AskRange? r = null) => new(AskTool.Collection, r, Artist: artist, Kind: kind, Genre: genre, Fact: fact);

        if (item && MostValuableWords().IsMatch(q)) return Of(AskCollectionFact.MostValuable);
        if (item && ValueWords().IsMatch(q)) return Of(AskCollectionFact.Value);
        if (GradingWords().IsMatch(q)) return Of(AskCollectionFact.NeedsGrading);
        if (NotPlayedWords().IsMatch(q) && (item || artist is not null || genre is not null || Regex.IsMatch(q, @"\bwhat\b", RegexOptions.IgnoreCase)))
            return Of(AskCollectionFact.NotPlayed, range ?? (Lately().IsMatch(q) ? new AskRange(context.Today.AddMonths(-6).AddDays(1), context.Today, "the last 6 months") : null));
        if (PlayVerbs().IsMatch(q)) return null;

        if (DoIOwn().Match(q) is { Success: true } own)
        {
            var what = own.Groups["what"].Value.Trim();
            var title = context.TitleNames.Where(t => t.Length > 1 && string.Equals(Squash(t, true), Squash(what, true), StringComparison.Ordinal)).FirstOrDefault()
                ?? context.TitleNames.Where(t => t.Length >= 4 && $" {Squash(what, true)} ".Contains($" {Squash(t, true)} ", StringComparison.Ordinal)).MaxBy(t => t.Length);
            if (title is not null) return Of(AskCollectionFact.Find) with { Name = title };
            // "Do I own X" and "X on vinyl" can only be about the collection; "do I have X" could be a task or a bill.
            var sure = own.Groups["verb"].Value.Equals("own", StringComparison.OrdinalIgnoreCase) || own.Groups["on"].Success && !own.Groups["inmy"].Success && KindOf(own.Groups["on"].Value) is not null || own.Groups["inmy"].Success;
            if (sure && artist is null && genre is null && !ItemWords().IsMatch(what) && !Regex.IsMatch(q, @"^\s*(?:what|which|how)\b", RegexOptions.IgnoreCase))
                return Of(AskCollectionFact.Find) with { Name = what };
        }
        if (item && AddedWords().IsMatch(q) && !Regex.IsMatch(q, @"\bhave\s+i\s+got\b|\bi['’]?ve\s+got\b", RegexOptions.IgnoreCase)
            || Regex.IsMatch(q, @"\bwhat\s+did\s+i\s+add\b", RegexOptions.IgnoreCase))
            return Of(AskCollectionFact.Newest, range);

        var countable = item && Regex.IsMatch(q, @"\bhow\s+many\b|\bhow\s+(?:big|large)\b", RegexOptions.IgnoreCase);
        if (countable || OwnWords().IsMatch(q) && (item || artist is not null || genre is not null))
        {
            if (artist is null && ByArtist().Match(q) is { Success: true } by) artist = by.Groups["artist"].Value.Trim();
            return Of(AskCollectionFact.Count);
        }
        return null;
    }

    /// <summary>records, CDs, cassettes, albums, games, books or movies; null for the whole collection.</summary>
    public static string? KindOf(string text)
    {
        bool Has(string pattern) => Regex.IsMatch(text, $@"\b(?:{pattern})\b", RegexOptions.IgnoreCase);
        return Has("cds?") ? "CDs" : Has("cassettes?|tapes?") ? "cassettes" : Has("games?") ? "games" : Has("books?") ? "books"
            : Has("movies?|films?|dvds?|blu-?rays?") ? "movies" : Has("records?|vinyls?|lps?") ? "records" : Has("albums?") ? "albums" : null;
    }

    public static string? MatchGenre(string question, IReadOnlyList<string> genres)
    {
        ArgumentNullException.ThrowIfNull(genres);
        var q = $" {Squash(question, true)} ";
        return genres.Where(g => g.Length > 2 && q.Contains($" {Squash(g, true)} ", StringComparison.Ordinal)).MaxBy(g => g.Length);
    }

    // ---------- the calendar ----------

    [GeneratedRegex(@"\bcalendar\b|\bschedule[d]?\b|\bagenda\b|\bappointments?\b|\bmeetings?\b|\bevents?\b|\bam\s+i\s+(?:free|busy|doing)\b|\bhappening\b|\bgoing\s+on\b|\bcoming\s+up\b|\b(?:day|week|weekend|month|tomorrow)\s+look(?:s|ing)?\b|\bmy\s+plans\b|\bany\s+plans\b", RegexOptions.IgnoreCase)]
    private static partial Regex AgendaWords();

    [GeneratedRegex(@"\bdo\s+i\s+have\b", RegexOptions.IgnoreCase)]
    private static partial Regex DoIHave();

    [GeneratedRegex(@"\btasks?\b|\bto-?dos?\b|\bdue\b|\boverdue\b|\bplanned\b|\bdeadlines?\b|\breminders?\b", RegexOptions.IgnoreCase)]
    private static partial Regex ListWords();

    [GeneratedRegex(@"^\s*when(?:['’]s|\s+is|\s+are|\s+do\s+i\s+(?:have|see|go\s+to)|\s+am\s+i\s+(?:seeing|going\s+to))\s+(?<what>[^?!]+?)\s*[?!.]*$", RegexOptions.IgnoreCase)]
    private static partial Regex WhenIs();

    [GeneratedRegex(@"\b(?:my|the|a|an|next|appointments?|appts?|due|scheduled|again|with|coming\s+up)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WhenFiller();

    /// <summary>How far ahead "when is…" looks.</summary>
    public const int LookAheadDays = 180;

    public static AskRequest? Agenda(string q, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (SpentWords().IsMatch(q)) return null;
        var today = context.Today;
        if (WhenIs().Match(q) is { Success: true } when)
        {
            var bare = Regex.Replace(WhenFiller().Replace(when.Groups["what"].Value, " "), @"\s+", " ").Trim();
            var what = bare.Length > 0 ? bare : "appointment";
            return new(AskTool.Agenda, new AskRange(today, today.AddDays(LookAheadDays), "the next 6 months"), Name: what);
        }
        if (ListWords().IsMatch(q)) return null;
        var ahead = AskDates.Ahead(q, today);
        if (AgendaWords().IsMatch(q) || DoIHave().IsMatch(q) && ahead is not null)
            return new(AskTool.Agenda, ahead ?? (Regex.IsMatch(q, @"\bweek\b", RegexOptions.IgnoreCase) ? AskDates.Range("this week", today)!
                : Regex.IsMatch(q, @"\bcoming\s+up\b|\bappointments?\b|\bmeetings?\b|\bevents?\b|\bplans\b", RegexOptions.IgnoreCase) ? new AskRange(today, today.AddDays(6), "the next 7 days")
                : new AskRange(today, today, "today")));
        return null;
    }
}
