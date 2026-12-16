using System.Text.RegularExpressions;

namespace LifeHub.Core.Insights.Ask;

/// <summary>
/// The built-in way to read a question: keywords and a few patterns, no model. It always runs in the
/// public demo and whenever the local model is off, slow or unsure, so Ask works on any server.
/// </summary>
public static partial class AskRules
{
    [GeneratedRegex(@"^(?:please\s+|can you\s+|could you\s+|hey\s+)*(?:remind\s+me|set\s+(?:a|an)\s+reminder|reminder|add\s+(?:a\s+)?reminder)\b[\s:,-]*(?:to\s+|about\s+|that\s+(?:i\s+(?:need\s+to|should|have\s+to)\s+)?|of\s+)?(?<what>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex RemindMe();

    [GeneratedRegex(@"^(?:please\s+|can you\s+|could you\s+)*(?:add|create|make|new|log)\s+(?:a\s+|an\s+)?(?:task|to-?do)\b[\s:,-]*(?:to\s+|for\s+|called\s+)?(?<what>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex AddTask();

    [GeneratedRegex(@"^(?:please\s+)?(?:add|put)\s+(?<what>.+?)\s+(?:to|on)\s+(?:my\s+|the\s+)?(?:list|tasks|task list|to-?do(?:\s+list)?|inbox)\b(?<rest>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex AddToList();

    [GeneratedRegex(@"^(?:to-?do|task)\s*[:-]\s*(?<what>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TodoPrefix();

    [GeneratedRegex(@"\b(?:what can you do|help|what do you know|how does this work|examples?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HelpWords();

    [GeneratedRegex(@"\bnet\s*worth\b|\bworth\b|\bassets?\b|\bdebts?\b", RegexOptions.IgnoreCase)]
    private static partial Regex NetWorthWords();

    [GeneratedRegex(@"\bnet\s*worth\b|\bassets?\b", RegexOptions.IgnoreCase)]
    private static partial Regex NetWorthProper();

    [GeneratedRegex(@"\bbills?\b|\bdue\s+to\s+pay\b|\bpayments?\s+due\b|\brent\s+due\b", RegexOptions.IgnoreCase)]
    private static partial Regex BillWords();

    [GeneratedRegex(@"\bspen[dt]\b|\bspending\b|\bcost\b|\bexpenses?\b|\bpaid\b|\bpay\s+for\b|\bbudget\b|\bmoney\b|\bwent\s+(?:to|on|towards?)\b|\bhow much\b.*\b(?:on|for|at)\b|\b(?:buy|bought)\b.*\b(?:at|from)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SpendWords();

    [GeneratedRegex(@"\bslept\b|\bsleep(?:ing)?\b|\bhours?\s+of\s+rest\b", RegexOptions.IgnoreCase)]
    private static partial Regex SleepWords();

    [GeneratedRegex(@"\breminders?\b|\bremind\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReminderWords();

    [GeneratedRegex(@"\bplay(?:s|ed|ing)?\b|\blisten(?:s|ed|ing)?\b|\bheard\b|\bspun\b|\bspin(?:s|ning)?\b|\brecords?\b|\bvinyl\b|\balbums?\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlayWords();

    [GeneratedRegex(@"\b(?:by|from)\s+(?<artist>[^?.!,]+?)(?:\s+(?:this|last|in|during|since|over|the)\b|[?.!,]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ByArtist();

    [GeneratedRegex(@"\b(?:played|listened\s+to|heard|spun|play)\s+(?<artist>[^?.!,]+?)(?:\s+(?:this|last|in|during|since|over|the|times?|lately|recently)\b|[?.!,]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex PlayedArtist();

    [GeneratedRegex(@"\btasks?\b|\bto-?dos?\b|\bdue\b|\boverdue\b|\bon my plate\b|\bplanned\b|\bdeadlines?\b|\bwhat(?:'s| is)\s+(?:on\s+)?(?:for\s+)?today\b|\bdo i have\b", RegexOptions.IgnoreCase)]
    private static partial Regex TaskWords();

    [GeneratedRegex(@"\bwish\s*list\b|\bwant\s*list\b|\bwants\s+list\b|\bwant(?:ed)?\s+to\s+buy\b|\bwishing\s+for\b", RegexOptions.IgnoreCase)]
    private static partial Regex WishlistWords();

    [GeneratedRegex(@"\b(?:under|below|less\s+than|cheaper\s+than|up\s+to)\s+\$?\s*(?<n>\d{1,5}(?:\.\d{1,2})?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnderPrice();

    [GeneratedRegex(@"\bgoals?\b|\bhow\s+close\b", RegexOptions.IgnoreCase)]
    private static partial Regex GoalWords();

    [GeneratedRegex(@"\bhabits?\b|\bstreaks?\b|\broutines?\b", RegexOptions.IgnoreCase)]
    private static partial Regex HabitWords();

    [GeneratedRegex(@"\bcompare[ds]?\b|\bcomparison\b|\bvs\.?(?!\w)|\bversus\b|\b(?:more|less|fewer|better|worse|longer|shorter)\s+than\b|\bthan\s+(?:last|the|in|before|usual)\b|\bthe\s+(?:week|month|year)\s+before\b|\bup\s+or\s+down\b", RegexOptions.IgnoreCase)]
    private static partial Regex CompareWords();

    [GeneratedRegex(@"\b(?:than|vs\.?|versus|compared\s+(?:to|with))(?!\w)", RegexOptions.IgnoreCase)]
    private static partial Regex ThanWord();

    [GeneratedRegex(@"\bwaiting\b|\bwait(?:ing)?\s+(?:on|for)\b|\bfollow[\s-]?ups?\b|\bstuck\s+on\s+(?:someone|others|people)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WaitingWords();

    [GeneratedRegex(@"\breach\s+out\b|\bkeep(?:ing)?\s+in\s+touch\b|\bcatch\s+up\s+with\b|\bwho\s+should\s+i\s+(?:call|text|talk|reach|contact|see|message)\b|\bhaven'?t\s+(?:i\s+)?(?:talked|spoken)\b|\bwho\s+(?:am\s+i|have\s+i)\s+(?:not\s+)?(?:talked|spoken)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PeopleWords();

    [GeneratedRegex(@"\bwins?\b|\baccomplish(?:ed|ments?)?\b|\bachievements?\b|\bbrag\b|\bwhat\s+did\s+i\s+(?:ship|achieve)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WinWords();

    [GeneratedRegex(@"\bdecisions?\b|\bdecided\b|\blook\s+back\b", RegexOptions.IgnoreCase)]
    private static partial Regex DecisionWords();

    [GeneratedRegex(@"\bstudy(?:ing)?\b|\bflash\s*cards?\b|\bcards?\s+(?:due|to\s+review)\b|\bdecks?\b", RegexOptions.IgnoreCase)]
    private static partial Regex StudyWords();

    [GeneratedRegex(@"\blent\b|\blend(?:ing)?\b|\bloaned\b|\bon\s+loan\b|\bborrow(?:ed|ing)?\b(?!\s+(?:money|\$|cash))|\bwho\s+has\s+my\b", RegexOptions.IgnoreCase)]
    private static partial Regex LoanWords();

    private static readonly string[] CategoryStopWords = ["and", "out", "the", "for", "other", "misc", "general", "down", "payment"];

    public static AskRequest Parse(string question, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var q = (question ?? "").Trim();
        if (q.Length == 0) return new(AskTool.Help);
        var today = context.Today;

        // ---------- drafts ----------
        if (RemindMe().Match(q) is { Success: true } rm)
        {
            var title = Tidy(AskDates.StripWhen(rm.Groups["what"].Value, today));
            if (title.Length > 0)
                return new(AskTool.DraftReminder, Title: title, Date: AskDates.Day(q, today) ?? today, Time: AskDates.Time(q));
        }
        var task = AddTask().Match(q) is { Success: true } at ? at.Groups["what"].Value
            : AddToList().Match(q) is { Success: true } al ? al.Groups["what"].Value + " " + al.Groups["rest"].Value
            : TodoPrefix().Match(q) is { Success: true } tp ? tp.Groups["what"].Value
            : null;
        if (task is not null)
        {
            var title = Tidy(AskDates.StripWhen(task, today));
            if (title.Length > 0) return new(AskTool.DraftTask, Title: title, Date: AskDates.Day(task, today));
        }

        // ---------- questions ----------
        var compare = CompareWords().IsMatch(q);
        // In a comparison the span asked about comes before "than"/"vs"; what follows is the baseline,
        // which is always the span just before it ("this month vs last month").
        var baseline = compare ? ThanWord().Match(q) : Match.Empty;
        var range = AskDates.Range(baseline.Success ? q[..baseline.Index] : q, today);
        if (HelpWords().IsMatch(q) && !SpendWords().IsMatch(q)) return new(AskTool.Help);
        if (WishlistWords().IsMatch(q))
            return new(AskTool.Wishlist, Under: UnderPrice().Match(q) is { Success: true } u ? decimal.Parse(u.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) : null);
        var goal = MatchName(q, context.GoalNames);
        if (GoalWords().IsMatch(q)) return new(AskTool.Goals, Name: goal);
        var habit = MatchName(q, context.HabitNames);
        if (HabitWords().IsMatch(q)) return new(AskTool.Habits, range ?? LastWeek(today), Name: habit);
        // People, Journal and Study: their words don't overlap money, sleep or plays.
        if (WaitingWords().IsMatch(q)) return new(AskTool.Waiting);
        if (PeopleWords().IsMatch(q)) return new(AskTool.People);
        if (WinWords().IsMatch(q)) return new(AskTool.Wins, range);
        if (DecisionWords().IsMatch(q)) return new(AskTool.Decisions);
        if (StudyWords().IsMatch(q) && habit is null) return new(AskTool.Study);
        if (LoanWords().IsMatch(q)) return new(AskTool.Loans);
        if (AskLookups.Collection(q, context) is { } collection) return collection;
        if (NetWorthProper().IsMatch(q)) return new(AskTool.NetWorth);
        if (AskLookups.Accounts(q, context) is { } accounts) return accounts;
        if (NetWorthWords().IsMatch(q)) return new(AskTool.NetWorth);
        if (AskLookups.IsIncome(q)) return new(AskTool.Income, range ?? AskDates.MonthOf(today, today));
        if (AskLookups.IsRecurring(q)) return new(AskTool.Subscriptions);
        // Looking ahead, one named day counts too ("what bills are due Friday").
        var ahead = AskDates.Ahead(q, today);
        if (BillWords().IsMatch(q)) return new(AskTool.Bills, ahead ?? new AskRange(today, today.AddDays(13), "the next two weeks"));

        var category = MatchCategory(q, context.Categories);
        if (SpendWords().IsMatch(q) || category is not null && Regex.IsMatch(q, @"\b(?:on|for)\b", RegexOptions.IgnoreCase))
        {
            // What comes after "than" is the baseline, never the thing bought.
            var (merchant, unmatched) = AskLookups.Store(baseline.Success ? q[..baseline.Index] : q, context);
            if (merchant is not null) category = null;
            return new(AskTool.Spending, range ?? AskDates.MonthOf(today, today), Category: category, Compare: compare,
                Merchant: merchant, Unmatched: category is null ? unmatched : null);
        }
        if (AskLookups.Agenda(q, context) is { } agenda) return agenda;

        // "How did I sleep" stays a sleep question unless a habit is named in full ("Sleep by 11").
        if (SleepWords().IsMatch(q) && (habit is null || MatchName(q, context.HabitNames, wholeOnly: true) is null))
            return new(AskTool.Sleep, range ?? new AskRange(today.AddDays(-7), today.AddDays(-1), "the last 7 nights"), Compare: compare);
        if (ReminderWords().IsMatch(q)) return new(AskTool.Reminders, ahead ?? new AskRange(today, today.AddDays(6), "the next 7 days"));
        // A habit or goal named on its own: "did I meditate this week?", "how's the reading goal?"
        if (habit is not null) return new(AskTool.Habits, range ?? LastWeek(today), Name: habit);
        if (goal is not null) return new(AskTool.Goals, Name: goal);

        var artist = MatchArtist(q, context.Artists);
        if (PlayWords().IsMatch(q) || artist is not null)
        {
            artist ??= ByArtist().Match(q) is { Success: true } by ? by.Groups["artist"].Value.Trim()
                : PlayedArtist().Match(q) is { Success: true } pa ? pa.Groups["artist"].Value.Trim() : null;
            if (artist is not null && IsFiller(artist)) artist = null;
            var span = range ?? (artist is null || compare ? AskDates.MonthOf(today, today) : null);
            return new(AskTool.Plays, span, Artist: artist, Compare: compare && span is not null);
        }

        if (TaskWords().IsMatch(q)) return new(AskTool.TasksDue, ahead ?? new AskRange(today, today, "today"));
        return new(AskTool.Help);
    }

    [GeneratedRegex(@"\bspen[dt]\b|\bspending\b|\bcost\b|\bexpenses?\b|\bpaid\b|\bpay\b|\bbuy\b|\bbought\b", RegexOptions.IgnoreCase)]
    private static partial Regex ClearSpendWords();

    [GeneratedRegex(@"\bplay(?:s|ed|ing)?\b|\blisten(?:s|ed|ing)?\b|\bheard\b|\bspun\b|\bspin(?:s|ning)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex ClearPlayWords();

    /// <summary>
    /// True when a question was placed on a loose word alone ("money", "records", "worth"), so a
    /// model, if there is one, may read it better. Questions placed on a clear word stand.
    /// </summary>
    public static bool IsLoose(string question, AskRequest request)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(request);
        return request.Tool switch
        {
            AskTool.Spending => request.Category is null && request.Merchant is null && !ClearSpendWords().IsMatch(question),
            AskTool.Plays => !ClearPlayWords().IsMatch(question),
            AskTool.NetWorth => !NetWorthProper().IsMatch(question),
            _ => false,
        };
    }

    [GeneratedRegex(@"^\s*(?:and|or|but|also|then|so)\b|^\s*(?:what|how)\s+about\b|^\s*(?:same|ok(?:ay)?)\b|^\s*(?:compared|vs\.?|versus)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FollowUpStart();

    [GeneratedRegex(@"^\s*(?:and\s+)?(?:(?:what|how)\s+about\s+)?", RegexOptions.IgnoreCase)]
    private static partial Regex About();

    /// <summary>
    /// A follow-up in the chat ("and last month?", "what about groceries?", "compared to last month?"):
    /// the previous question, with only what the new one names changed. Null when the new question
    /// isn't a follow-up or changes nothing, so it falls through to help as before.
    /// </summary>
    public static AskRequest? FollowUp(string question, AskRequest previous, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(context);
        var q = (question ?? "").Trim();
        if (q.Length == 0 || previous.Tool is AskTool.Help or AskTool.DraftTask or AskTool.DraftReminder) return null;
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (!FollowUpStart().IsMatch(q) && words > 6) return null;

        var today = context.Today;
        var compare = CompareWords().IsMatch(q);
        var baseline = compare ? ThanWord().Match(q) : Match.Empty;
        var asked = baseline.Success ? q[..baseline.Index] : q;
        var range = previous.Tool is AskTool.Agenda or AskTool.TasksDue or AskTool.Reminders or AskTool.Bills
            ? AskDates.Ahead(asked, today) : AskDates.Range(asked, today);
        var next = previous;
        if (range is not null && previous.Range is not null) next = next with { Range = range };
        if (compare && previous.Tool is AskTool.Spending or AskTool.Sleep or AskTool.Plays) next = next with { Compare = true };
        switch (previous.Tool)
        {
            case AskTool.Spending when MatchCategory(q, context.Categories) is { } category:
                next = next with { Category = category, Merchant = null, Unmatched = null };
                break;
            case AskTool.Spending when Regex.IsMatch(q, @"\b(?:everything|all|in total|overall|total)\b", RegexOptions.IgnoreCase):
                next = next with { Category = null, Merchant = null, Unmatched = null };
                break;
            case AskTool.Spending when AskLookups.Store(About().Replace(q, "on "), context).Merchant is { } merchant:
                next = next with { Category = null, Merchant = merchant, Unmatched = null };
                break;
            case AskTool.Accounts when AskLookups.MatchAccount(q, context.AccountNames) is { } account:
                next = next with { Name = account };
                break;
            case AskTool.Collection when previous.Fact != AskCollectionFact.Find:
                next = next with
                {
                    Kind = AskLookups.KindOf(q) ?? next.Kind,
                    Artist = MatchArtist(q, context.Artists) ?? next.Artist,
                    Genre = AskLookups.MatchGenre(q, context.GenreNames) ?? next.Genre,
                };
                break;
            case AskTool.Plays when MatchArtist(q, context.Artists) is { } artist:
                next = next with { Artist = artist };
                break;
            case AskTool.Habits when MatchName(q, context.HabitNames) is { } habit:
                next = next with { Name = habit };
                break;
            case AskTool.Goals when MatchName(q, context.GoalNames) is { } goal:
                next = next with { Name = goal };
                break;
        }
        // A range on a question that had none ("bills" → "and next month?") is allowed where ranges mean something.
        if (range is not null && previous.Range is null && previous.Tool is AskTool.Bills or AskTool.TasksDue or AskTool.Reminders or AskTool.Wins or AskTool.Plays)
            next = next with { Range = range };
        return next == previous ? null : next;
    }

    /// <summary>The longest category named in the question, or one whose distinctive word appears ("dining" → "Dining out").</summary>
    public static string? MatchCategory(string question, IReadOnlyList<string> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var q = question.ToLowerInvariant();
        var whole = categories.Where(c => c.Length > 1 && Regex.IsMatch(q, $@"\b{Regex.Escape(c.ToLowerInvariant())}\b"))
            .OrderByDescending(c => c.Length).FirstOrDefault();
        if (whole is not null) return whole;
        return categories
            .Select(c => (Name: c, Hit: Words(c).Where(w => w.Length >= 4 && !CategoryStopWords.Contains(w))
                .Any(w => Regex.IsMatch(q, $@"\b{Regex.Escape(w)}(?:s|es)?\b") || w.EndsWith("ies", StringComparison.Ordinal) && Regex.IsMatch(q, $@"\b{Regex.Escape(w[..^3])}y\b")
                    || w.EndsWith('s') && Regex.IsMatch(q, $@"\b{Regex.Escape(w[..^1])}\b"))))
            .Where(x => x.Hit).Select(x => x.Name).FirstOrDefault();
    }

    private static AskRange LastWeek(DateOnly today) => new(today.AddDays(-6), today, "the last 7 days");

    /// <summary>
    /// A habit or goal the question names: the whole name, or one of its distinctive words, allowing
    /// for word endings ("meditate" finds "Meditation", "reading" finds "Read 20 books").
    /// </summary>
    public static string? MatchName(string question, IReadOnlyList<string> names, bool wholeOnly = false)
    {
        ArgumentNullException.ThrowIfNull(names);
        var q = question.ToLowerInvariant();
        var whole = names.Where(n => n.Length > 2 && Regex.IsMatch(q, $@"(?<!\w){Regex.Escape(n.ToLowerInvariant())}(?!\w)"))
            .OrderByDescending(n => n.Length).FirstOrDefault();
        if (whole is not null || wholeOnly) return whole;
        var asked = Regex.Matches(q, @"[a-z]{4,}").Select(m => m.Value).Where(w => !NameStopWords.Contains(w)).ToList();
        return names.FirstOrDefault(n => Words(n).Where(w => w.Length >= 4 && !NameStopWords.Contains(w))
            .Any(w => asked.Any(a => Stem(a) == Stem(w))));
    }

    private static readonly string[] NameStopWords = ["goal", "goals", "habit", "habits", "this", "that", "with", "week", "month", "year", "days", "much", "many", "have", "been", "doing", "going", "times", "every", "daily", "more", "less", "than", "last", "next", "what", "when", "about"];

    /// <summary>A rough stem: the first five letters, or the word less a common ending.</summary>
    private static string Stem(string w)
    {
        foreach (var end in new[] { "ation", "ing", "ed", "es", "s", "e" })
            if (w.Length - end.Length >= 4 && w.EndsWith(end, StringComparison.Ordinal)) { w = w[..^end.Length]; break; }
        return w.Length > 5 ? w[..5] : w;
    }

    /// <summary>The longest artist in the library named in the question.</summary>
    public static string? MatchArtist(string question, IReadOnlyList<string> artists)
    {
        ArgumentNullException.ThrowIfNull(artists);
        var q = question.ToLowerInvariant();
        return artists.Where(a => a.Length >= 3 && Regex.IsMatch(q, $@"(?<!\w){Regex.Escape(a.ToLowerInvariant())}(?!\w)"))
            .OrderByDescending(a => a.Length).FirstOrDefault();
    }

    private static IEnumerable<string> Words(string s) =>
        s.ToLowerInvariant().Split([' ', '&', '/', '-', ','], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsFiller(string s) =>
        s.Length < 2 || Regex.IsMatch(s, @"^(?:this|last|next|past|in|during|since|over|today|yesterday|so far|ever|all time)\b", RegexOptions.IgnoreCase)
        || Regex.IsMatch(s, @"^(?:the\s+)?(?:most|anything|something|records?|albums?|vinyl|music|it|that|this|them|lately|recently|much|many)$", RegexOptions.IgnoreCase);

    /// <summary>Trims stray punctuation and capitalises the first letter of a drafted title.</summary>
    private static string Tidy(string title)
    {
        var t = title.Trim().Trim('"', '\'', '“', '”').Trim();
        if (t.Length > 300) t = t[..300];
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }
}
