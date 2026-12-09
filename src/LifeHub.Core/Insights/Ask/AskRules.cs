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

    [GeneratedRegex(@"\bbills?\b|\bdue\s+to\s+pay\b|\bpayments?\s+due\b|\brent\s+due\b", RegexOptions.IgnoreCase)]
    private static partial Regex BillWords();

    [GeneratedRegex(@"\bspen[dt]\b|\bspending\b|\bcost\b|\bexpenses?\b|\bpaid\b|\bpay\s+for\b|\bbudget\b|\bmoney\b|\bhow much\b.*\b(?:on|for)\b", RegexOptions.IgnoreCase)]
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
        var range = AskDates.Range(q, today);
        if (HelpWords().IsMatch(q) && !SpendWords().IsMatch(q)) return new(AskTool.Help);
        if (NetWorthWords().IsMatch(q)) return new(AskTool.NetWorth);
        if (BillWords().IsMatch(q)) return new(AskTool.Bills, range ?? new AskRange(today, today.AddDays(13), "the next two weeks"));

        var category = MatchCategory(q, context.Categories);
        if (SpendWords().IsMatch(q) || category is not null && Regex.IsMatch(q, @"\b(?:on|for)\b", RegexOptions.IgnoreCase))
            return new(AskTool.Spending, range ?? AskDates.MonthOf(today, today), Category: category);

        if (SleepWords().IsMatch(q)) return new(AskTool.Sleep, range ?? new AskRange(today.AddDays(-7), today.AddDays(-1), "the last 7 nights"));
        if (ReminderWords().IsMatch(q)) return new(AskTool.Reminders, range ?? new AskRange(today, today.AddDays(6), "the next 7 days"));

        var artist = MatchArtist(q, context.Artists);
        if (PlayWords().IsMatch(q) || artist is not null)
        {
            artist ??= ByArtist().Match(q) is { Success: true } by ? by.Groups["artist"].Value.Trim()
                : PlayedArtist().Match(q) is { Success: true } pa ? pa.Groups["artist"].Value.Trim() : null;
            if (artist is not null && IsFiller(artist)) artist = null;
            return new(AskTool.Plays, range ?? (artist is null ? AskDates.MonthOf(today, today) : null), Artist: artist);
        }

        if (TaskWords().IsMatch(q)) return new(AskTool.TasksDue, range ?? new AskRange(today, today, "today"));
        return new(AskTool.Help);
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
                .Any(w => Regex.IsMatch(q, $@"\b{Regex.Escape(w)}(?:s|es)?\b") || w.EndsWith('s') && Regex.IsMatch(q, $@"\b{Regex.Escape(w[..^1])}\b"))))
            .Where(x => x.Hit).Select(x => x.Name).FirstOrDefault();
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
