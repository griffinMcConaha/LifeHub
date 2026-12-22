using System.Text.RegularExpressions;

namespace LifeHub.Core.Mail;

public enum FollowUpKind
{
    /// <summary>Someone asked you something and you haven't replied.</summary>
    Reply,
    /// <summary>You asked someone something and they haven't answered.</summary>
    Nudge,
}

/// <summary>A mail worth following up, with the line that makes it one.</summary>
public sealed record FollowUp(FollowUpKind Kind, string MessageId, string Who, string Subject, DateTimeOffset Date, string? Ask)
{
    /// <summary>A task title for it, in your words: "Reply to Dana: Saturday plans".</summary>
    public string TaskTitle => Kind == FollowUpKind.Reply
        ? $"Reply to {Who}: {Subject}"
        : $"Follow up on \u201c{Subject}\u201d";
}

/// <summary>
/// Follow-ups from your mail (decision 091), by fixed rules so the same mail always gives the same list:
/// a mail from a person that asks you something, with nothing from you on the same subject since; and
/// a mail you sent that asks something, three days or more with no answer on that subject. Nothing is
/// sent or changed in your mail; you choose what becomes a task.
/// </summary>
public static partial class MailFollowUps
{
    public const int Max = 8;
    public const int LookbackDays = 14;
    public const int NudgeAfterDays = 3;
    /// <summary>A day to answer before a mail counts as waiting on you.</summary>
    public const int ReplyAfterHours = 20;

    /// <summary>Your inbox, minus Gmail's promotions, social, updates and forums tabs.</summary>
    public static string InboxQuery => $"in:inbox newer_than:{LookbackDays}d -category:promotions -category:social -category:updates -category:forums";

    public static string SentQuery => $"in:sent newer_than:{LookbackDays + 7}d";

    private static readonly string[] Robots =
    [
        "noreply", "no-reply", "no_reply", "donotreply", "do-not-reply", "notifications", "notification", "mailer-daemon",
        "postmaster", "bounce", "alerts", "alert@", "news@", "newsletter", "updates@", "support@", "billing@", "receipts", "orders@",
        "account", "info@", "hello@", "team@", "marketing", "calendar-notification", "invitations",
    ];

    private static readonly string[] AskPhrases =
    [
        "can you", "could you", "would you", "will you", "are you able", "are you free", "are you available",
        "let me know", "please confirm", "please send", "please reply", "please let", "get back to me",
        "what do you think", "thoughts?", "when can", "when are you", "do you have", "any update", "following up",
    ];

    /// <summary>A mail from a person, not a service or a list.</summary>
    public static bool FromPerson(MailMessage m) =>
        !Robots.Any(r => m.FromAddress.Contains(r, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Re: Fwd: Saturday plans" and "saturday plans" are the same thread.</summary>
    public static string Topic(string subject) =>
        Spaces().Replace(Prefixes().Replace(subject ?? "", ""), " ").Trim().ToLowerInvariant();

    /// <summary>The first sentence that asks something, from the part of the mail above any quoted reply.</summary>
    public static string? AskIn(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var own = OwnPart(text);
        foreach (var sentence in Sentences().Split(own).Select(s => Spaces().Replace(s, " ").Trim()).Where(s => s.Length is > 3 and < 400))
        {
            if (sentence.EndsWith('?') || AskPhrases.Any(p => sentence.Contains(p, StringComparison.OrdinalIgnoreCase)))
                return sentence.Length <= 200 ? sentence : sentence[..200].TrimEnd() + "…";
        }
        return null;
    }

    /// <summary>The mail's own words: everything before "On … wrote:", a line of "&gt;" quotes or a forwarded header.</summary>
    public static string OwnPart(string text)
    {
        var cut = text.Length;
        foreach (var marker in new[] { QuoteHeader().Match(text), QuotedLine().Match(text), Forwarded().Match(text), Signature().Match(text) })
            if (marker.Success && marker.Index < cut) cut = marker.Index;
        var own = text[..cut];
        return own.Length <= 3000 ? own : own[..3000];
    }

    public static IReadOnlyList<FollowUp> Find(IReadOnlyList<MailMessage> inbox, IReadOnlyList<MailMessage> sent, string? me,
        DateTimeOffset now, IReadOnlySet<string> dismissed)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        ArgumentNullException.ThrowIfNull(sent);
        ArgumentNullException.ThrowIfNull(dismissed);
        bool IsMe(MailMessage m) => me is not null && string.Equals(m.FromAddress, me, StringComparison.OrdinalIgnoreCase);

        var lastSent = sent.Where(m => me is null || IsMe(m)).GroupBy(m => Topic(m.Subject)).ToDictionary(g => g.Key, g => g.Max(m => m.Date));
        var lastHeard = inbox.Where(m => !IsMe(m)).GroupBy(m => Topic(m.Subject)).ToDictionary(g => g.Key, g => g.Max(m => m.Date));
        var since = now.AddDays(-LookbackDays);
        var list = new List<FollowUp>();

        // Waiting on you: the newest asking mail per subject, older than a day, with nothing from you after it.
        foreach (var g in inbox.Where(m => !IsMe(m) && m.Date >= since && FromPerson(m)).GroupBy(m => Topic(m.Subject)))
        {
            var m = g.OrderByDescending(x => x.Date).First();
            if (dismissed.Contains(m.Id) || now - m.Date < TimeSpan.FromHours(ReplyAfterHours)) continue;
            if (lastSent.TryGetValue(g.Key, out var replied) && replied >= m.Date) continue;
            if (AskIn(m.Text) is not { } ask) continue;
            list.Add(new(FollowUpKind.Reply, m.Id, string.IsNullOrWhiteSpace(m.FromName) ? m.FromAddress : m.FromName.Trim(), Clean(m.Subject), m.Date, ask));
        }

        // Waiting on them: your newest asking mail per subject, three days old, with no answer since.
        foreach (var g in sent.Where(m => (me is null || IsMe(m)) && m.Date >= since).GroupBy(m => Topic(m.Subject)))
        {
            var m = g.OrderByDescending(x => x.Date).First();
            if (dismissed.Contains(m.Id) || now - m.Date < TimeSpan.FromDays(NudgeAfterDays)) continue;
            if (lastHeard.TryGetValue(g.Key, out var heard) && heard >= m.Date) continue;
            if (AskIn(m.Text) is not { } ask) continue;
            list.Add(new(FollowUpKind.Nudge, m.Id, "", Clean(m.Subject), m.Date, ask));
        }

        return [.. list.OrderBy(f => f.Kind).ThenBy(f => f.Date).Take(Max)];
    }

    private static string Clean(string subject)
    {
        var s = Spaces().Replace(Prefixes().Replace(subject ?? "", ""), " ").Trim();
        if (s.Length == 0) s = "(no subject)";
        return s.Length <= 120 ? s : s[..120].TrimEnd() + "…";
    }

    [GeneratedRegex(@"^\s*((re|fwd?|aw|wg)\s*(\[\d+\])?\s*:\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex Prefixes();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<=[.!?])\s+|\n{2,}")]
    private static partial Regex Sentences();

    [GeneratedRegex(@"(?m)^\s*On .{5,200}wrote:\s*$")]
    private static partial Regex QuoteHeader();

    [GeneratedRegex(@"(?m)^\s*>")]
    private static partial Regex QuotedLine();

    [GeneratedRegex(@"(?im)^\s*(-{2,}\s*Forwarded message|Begin forwarded message|From: .+\r?\n(Sent|Date): )")]
    private static partial Regex Forwarded();

    [GeneratedRegex(@"(?m)^--\s*$")]
    private static partial Regex Signature();
}
