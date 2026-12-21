using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LifeHub.Core.Mail;

namespace LifeHub.Core.Finance;

public enum MailFindingKind
{
    /// <summary>A receipt or order confirmation with a total: money out.</summary>
    Purchase,
    /// <summary>A refund, or money someone sent back (a Venmo "paid you").</summary>
    Refund,
    /// <summary>A card issuer confirming a payment: a transfer, not spending.</summary>
    CardPayment,
    /// <summary>A bill with an amount and a due date: something coming up, not yet paid.</summary>
    Bill,
    /// <summary>"A new pay statement is available": a paycheck is on its way. These carry no amount.</summary>
    PayStatement,
}

/// <summary>
/// What one email says about money. Only these fields are taken from the mail: no card or account
/// numbers, addresses or order numbers, and the merchant's name has long digit runs removed.
/// </summary>
public sealed record MailFinding(
    string MessageId,
    MailFindingKind Kind,
    string Merchant,
    decimal? Amount,
    DateOnly Date,
    DateOnly? DueDate,
    string? Account,
    string Sender)
{
    /// <summary>A short stable tag for the mail, written into the row's notes so the same email is never added twice.</summary>
    public string Marker => FinanceMail.Marker(MessageId);
}

/// <summary>A row LifeHub adds to the Transactions tab. Columns not named here are left to the sheet's own formulas.</summary>
public sealed record NewTransaction(
    DateOnly Date,
    string Description,
    decimal Amount,
    string Type,
    string? Category,
    string? NeedWant,
    string? BudgetSection,
    string? Account,
    string Source,
    string Notes);

/// <summary>What a mail check would do against the current sheet.</summary>
public sealed record MailSyncPlan(
    IReadOnlyList<(MailFinding Finding, NewTransaction Row)> ToAdd,
    IReadOnlyList<MailFinding> AlreadyInSheet,
    IReadOnlyList<MailFinding> BillsNotInSheet,
    IReadOnlyList<MailFinding> PayWithoutDeposit);

/// <summary>
/// Reads pay, bills and charges out of the owner's email (decision 080). Rules only, no model: a
/// mail counts only when it names an amount next to a word like Total, Payment amount or Amount due,
/// so a sale or a newsletter never becomes a charge.
/// </summary>
public static partial class FinanceMail
{
    /// <summary>The Gmail search a check runs: money words, last <paramref name="days"/> days, never promotions, social or sent mail.</summary>
    public static string Query(int days) =>
        $"newer_than:{days}d -category:promotions -category:social -in:sent -in:drafts " +
        "{receipt order purchase payment paid refund refunded invoice bill statement total \"pay statement\"}";

    /// <summary>Where a row came from, as the sheet's Source column already says it for imports.</summary>
    public const string SourcePrefix = "Email • LifeHub";

    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public static string Marker(string messageId) =>
        "[mail:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(messageId)))[..8] + "]";

    /// <summary>The finding for one email, or null when it isn't a money mail LifeHub can read with confidence.</summary>
    public static MailFinding? Read(MailMessage mail, IReadOnlyList<string> accountNames, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(accountNames);
        var subject = Clean(mail.Subject);
        var body = Clean(mail.Text);
        var all = subject + "\n" + body;
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(mail.Date, zone).DateTime);
        var sender = SenderName(mail);
        var account = AccountIn(all, sender, accountNames);
        MailFinding Make(MailFindingKind kind, string merchant, decimal? amount, DateOnly? due = null) =>
            new(mail.Id, kind, Tidy(merchant), amount, date, due, account, sender);

        if (Skip().IsMatch(subject)) return null;

        if (PayStatement().IsMatch(all))
        {
            var employer = Employer().Match(body);
            return Make(MailFindingKind.PayStatement, employer.Success ? employer.Groups["n"].Value : sender, null);
        }

        if (mail.FromAddress.EndsWith("venmo.com", StringComparison.OrdinalIgnoreCase))
        {
            var paid = VenmoPaid().Match(subject);
            if (paid.Success && Amount(paid.Groups["a"].Value) is { } out1) return Make(MailFindingKind.Purchase, "Venmo • " + paid.Groups["n"].Value.Trim(), out1);
            var got = VenmoGot().Match(subject);
            if (got.Success && Amount(got.Groups["a"].Value) is { } in1) return Make(MailFindingKind.Refund, "Venmo from " + got.Groups["n"].Value.Trim(), in1);
            return null;
        }

        if (CardPaid().IsMatch(all) && LabelledAmount(PaymentAmount(), all) is { } payment)
            return Make(MailFindingKind.CardPayment, account ?? sender, payment);

        if (Refund().IsMatch(subject) && (LabelledAmount(RefundAmount(), all) ?? Total(all)) is { } refund)
            return Make(MailFindingKind.Refund, sender, refund);

        if (BillWords().IsMatch(all) && LabelledAmount(AmountDue(), all) is { } due)
        {
            var dueOn = DueDate().Match(all) is { Success: true } m ? ParseDate(m.Groups["d"].Value, date) : null;
            return Make(MailFindingKind.Bill, sender, due, dueOn);
        }

        if (ReceiptWords().IsMatch(subject) && Total(all) is { } total)
            return Make(MailFindingKind.Purchase, Item(mail, sender, body), total);

        return null;
    }

    /// <summary>
    /// Matches findings against the sheet: a mail already marked in a row's notes, or a row with
    /// the same amount a few days either side, is already there. <paramref name="handled"/> holds
    /// markers LifeHub added before, so a row the owner deleted isn't added back.
    /// </summary>
    public static MailSyncPlan Plan(IReadOnlyList<MailFinding> findings, FinanceSnapshot snapshot, IReadOnlySet<string> handled, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(handled);
        var sectionByCategory = snapshot.Transactions
            .Where(t => t.Category is not null && t.BudgetSection is { Length: > 0 } s && !s.Equals("Uncategorized", StringComparison.OrdinalIgnoreCase))
            .GroupBy(t => t.Category!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.GroupBy(t => t.BudgetSection!).OrderByDescending(x => x.Count()).First().Key, StringComparer.OrdinalIgnoreCase);

        var add = new List<(MailFinding, NewTransaction)>();
        var already = new List<MailFinding>();
        var bills = new List<MailFinding>();
        var pay = new List<MailFinding>();
        // The same charge often comes twice (order placed, then a receipt): one row per sender, amount and day or so.
        var unique = findings
            .GroupBy(f => (f.Kind, f.Amount, f.Sender))
            .SelectMany(g => g.OrderBy(f => f.Date).Aggregate(new List<MailFinding>(), (kept, f) =>
            {
                if (!kept.Any(k => Math.Abs(k.Date.DayNumber - f.Date.DayNumber) <= 1)) kept.Add(f);
                return kept;
            }))
            .OrderBy(f => f.Date)
            .ToList();

        foreach (var f in unique)
        {
            switch (f.Kind)
            {
                case MailFindingKind.PayStatement:
                    var deposit = snapshot.Transactions.Any(t => string.Equals(t.Type, "Income", StringComparison.OrdinalIgnoreCase)
                        && t.Date.DayNumber >= f.Date.DayNumber - 2 && t.Date.DayNumber <= f.Date.DayNumber + 4);
                    if (!deposit && today.DayNumber - f.Date.DayNumber <= 7) pay.Add(f);
                    continue;
                case MailFindingKind.Bill:
                    var onSheet = snapshot.Bills.Any(b => (b.Amount == f.Amount && b.DueDate is { } d && f.DueDate is { } fd && Math.Abs(d.DayNumber - fd.DayNumber) <= 5)
                        || (SharesWord(b.Name, f.Merchant) && (f.DueDate is null || (b.DueDate is { } bd && Math.Abs(bd.DayNumber - f.DueDate.Value.DayNumber) <= 10))));
                    var paidAlready = snapshot.Transactions.Any(t => t.Amount == f.Amount && t.Date.DayNumber >= f.Date.DayNumber - 3);
                    if (!onSheet && !paidAlready && (f.DueDate is null || f.DueDate.Value.DayNumber >= today.DayNumber - 3)) bills.Add(f);
                    continue;
            }

            if (f.Amount is not { } amount) continue;
            if (handled.Contains(f.Marker) || snapshot.Transactions.Any(t => t.Notes?.Contains(f.Marker, StringComparison.Ordinal) == true))
            {
                already.Add(f);
                continue;
            }
            var twin = snapshot.Transactions.Any(t => t.Amount == amount
                && t.Date.DayNumber >= f.Date.DayNumber - 3 && t.Date.DayNumber <= f.Date.DayNumber + 7);
            if (twin)
            {
                already.Add(f);
                continue;
            }
            add.Add((f, Row(f, amount, snapshot, sectionByCategory)));
        }
        return new MailSyncPlan(add, already, bills, pay);
    }

    private static NewTransaction Row(MailFinding f, decimal amount, FinanceSnapshot snapshot, IReadOnlyDictionary<string, string> sectionByCategory)
    {
        var (type, description) = f.Kind switch
        {
            MailFindingKind.Refund => ("Refund", f.Merchant.StartsWith("Venmo", StringComparison.Ordinal) ? f.Merchant : f.Merchant + " refund"),
            MailFindingKind.CardPayment => ("Transfer", f.Merchant + " card payment"),
            _ => ("Expense", f.Merchant),
        };
        string? category = null, needWant = null, section = null;
        if (f.Kind != MailFindingKind.CardPayment)
        {
            var probe = new FinanceTransaction(0, f.Date, description, amount, type, null, null, null, false, false, null, null, null, null);
            var suggestion = FinanceViews.Suggest(snapshot.Rules, description) ?? FinanceViews.FromHistory(snapshot, probe);
            if (suggestion is not null)
            {
                category = suggestion.Category;
                needWant = suggestion.NeedWant;
                section = sectionByCategory.TryGetValue(category, out var s) ? s : null;
            }
            else
            {
                // The sheet counts "Review" in Need / Want as waiting to be sorted.
                needWant = "Review";
            }
        }
        var on = f.Date.ToString("MMM d, yyyy", Us);
        var notes = $"Added by LifeHub from {f.Sender}'s email of {f.Date.ToString("MMM d", Us)}. Not matched to a statement yet. {f.Marker}";
        return new NewTransaction(f.Date, description, amount, type, category, needWant, section, f.Account, $"{SourcePrefix} • {on}", notes);
    }

    // ---------------------------------------------------------------- reading the text

    private static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var s = text.Replace('|', ' ').Replace('\u00a0', ' ').Replace("&amp;", "&", StringComparison.Ordinal).Replace("&#39;", "'", StringComparison.Ordinal);
        s = Links().Replace(s, " ");
        s = Spaces().Replace(s, " ");
        return s.Length > 20_000 ? s[..20_000] : s;
    }

    private static string SenderName(MailMessage mail)
    {
        var name = mail.FromName;
        if (string.IsNullOrWhiteSpace(name) || name.Contains('@', StringComparison.Ordinal))
        {
            var domain = mail.FromAddress.Split('@').LastOrDefault() ?? "";
            var parts = domain.Split('.', StringSplitOptions.RemoveEmptyEntries);
            name = parts.Length >= 2 ? parts[^2] : domain;
            name = name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : "Email";
        }
        // "Capital One | Quicksilver" → "Capital One"; "Dunkin' Rewards" → "Dunkin'".
        name = name.Split('|')[0];
        name = SenderNoise().Replace(name, "");
        return Tidy(name);
    }

    /// <summary>Apple and Google Play receipts name the subscription a few lines down; it says more than "Apple".</summary>
    private static string Item(MailMessage mail, string sender, string body)
    {
        if (sender is "Apple" or "Google Play" or "Google Payments")
        {
            var lines = mail.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindIndex(lines, l => l.StartsWith("Apple Account", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Order number", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < lines.Length && lines[at + 1].Length is > 2 and < 60 && !lines[at + 1].Contains('$', StringComparison.Ordinal))
                return lines[at + 1];
        }
        _ = body;
        return sender;
    }

    private static string? AccountIn(string text, string sender, IReadOnlyList<string> accountNames)
    {
        string? best = null;
        foreach (var full in accountNames)
        {
            var name = full.Split('•')[0].Trim();
            if (name.Length < 4) continue;
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToList();
            var phrase = text.Contains(name, StringComparison.OrdinalIgnoreCase);
            var inSender = words.Count > 0 && words.All(w => (sender + " " + text[..Math.Min(text.Length, 400)]).Contains(w, StringComparison.OrdinalIgnoreCase))
                && words.Any(w => sender.Contains(w, StringComparison.OrdinalIgnoreCase));
            if ((phrase || inSender) && (best is null || full.Length > best.Length)) best = full;
        }
        return best;
    }

    private static decimal? LabelledAmount(Regex label, string text)
    {
        var m = label.Matches(text).LastOrDefault();
        return m is null ? null : Amount(m.Groups["a"].Value);
    }

    /// <summary>The order total: the last "Total" line, or subtotal plus tax when the receipt names the card instead of "Total".</summary>
    private static decimal? Total(string text)
    {
        if (LabelledAmount(TotalLine(), text) is { } total) return total;
        var sub = LabelledAmount(Subtotal(), text);
        var tax = LabelledAmount(Tax(), text);
        if (sub is { } s && tax is { } t)
        {
            var sum = s + t;
            if (text.Contains("$" + sum.ToString("N2", CultureInfo.InvariantCulture), StringComparison.Ordinal)) return sum;
        }
        return null;
    }

    private static decimal? Amount(string text) =>
        SheetValues.Money(text) is { } v && v > 0 && v < 10_000 ? v : null;

    private static DateOnly? ParseDate(string text, DateOnly mailDate)
    {
        var s = text.Trim().TrimEnd('.', ',');
        if (SheetValues.Date(s) is { } d) return d;
        foreach (var f in new[] { "MMM d", "MMMM d", "M/d" })
        {
            if (DateTime.TryParseExact(s, f, Us, DateTimeStyles.AllowWhiteSpaces, out var x))
            {
                var guess = new DateOnly(mailDate.Year, x.Month, x.Day);
                return guess < mailDate.AddDays(-60) ? guess.AddYears(1) : guess;
            }
        }
        return null;
    }

    private static bool SharesWord(string a, string b) =>
        a.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.Length >= 4 && b.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>Trimmed, no ® or ™, and no run of four or more digits (store numbers, card or account digits).</summary>
    private static string Tidy(string text)
    {
        var s = text.Replace("®", "", StringComparison.Ordinal).Replace("™", "", StringComparison.Ordinal);
        s = LongDigits().Replace(s, "");
        s = Spaces().Replace(s, " ").Trim(' ', '-', '•', ',', '.', '#');
        return s.Length > 60 ? s[..60].TrimEnd() : s.Length == 0 ? "Email" : s;
    }

    private const string Money = @"\$\s?(?<a>\d{1,3}(?:,\d{3})*\.\d{2})";

    [GeneratedRegex(@"\b(declined|shipped|has shipped|delivered|out for delivery|on (?:its|the) way|tracking|% off|sale\b|deals?\b|offer|points|survey|rate your|review your|cart|wishlist|price drop|newsletter|cancel(?:led|ed)? order|security|sign[- ]in|password|verification)", RegexOptions.IgnoreCase)]
    private static partial Regex Skip();

    [GeneratedRegex(@"\bpay (?:statement|stub)\b|\bpaystub\b", RegexOptions.IgnoreCase)]
    private static partial Regex PayStatement();

    [GeneratedRegex(@"statement is available from (?<n>[A-Z][A-Za-z&.' -]{1,40}?)(?:,? Inc\.?)?(?:[ .,]|$)")]
    private static partial Regex Employer();

    [GeneratedRegex(@"^You paid (?<n>[^$]{1,40}?) " + Money, RegexOptions.IgnoreCase)]
    private static partial Regex VenmoPaid();

    [GeneratedRegex(@"^(?<n>[^$]{1,40}?) paid you " + Money, RegexOptions.IgnoreCase)]
    private static partial Regex VenmoGot();

    [GeneratedRegex(@"thanks for your payment|(?:we've|we have) received your payment|payment (?:has been )?(?:received|posted)|payment confirmation", RegexOptions.IgnoreCase)]
    private static partial Regex CardPaid();

    [GeneratedRegex(@"(?:payment amount|payment of|amount paid)\s*:?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex PaymentAmount();

    [GeneratedRegex(@"\brefund", RegexOptions.IgnoreCase)]
    private static partial Regex Refund();

    [GeneratedRegex(@"(?:refund(?:ed)?(?: amount| total)?(?: of)?|credited|amount refunded)\s*:?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex RefundAmount();

    [GeneratedRegex(@"\b(?:your (?:\w+ )?bill|bill is ready|bill is available|amount due|balance due|payment due|due date|e-?bill)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BillWords();

    [GeneratedRegex(@"(?:total amount due|amount due|balance due|current charges|total due)\s*:?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex AmountDue();

    [GeneratedRegex(@"(?i:due date|due on|due by|payment due|is due|due)\s*:?\s*(?<d>(?:[A-Z][a-z]{2,8}\.? \d{1,2}(?:, \d{4})?)|(?:\d{1,2}/\d{1,2}(?:/\d{2,4})?))")]
    private static partial Regex DueDate();

    [GeneratedRegex(@"\b(receipt|order|purchase|confirmation|invoice|thanks for|thank you for|your payment|transaction)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReceiptWords();

    [GeneratedRegex(@"(?<![a-z])(?<!sub)(?<!saved a )(?:order total|grand total|total charged|amount charged|total paid|charged|total)\b\s*:?\s*(?:\(\w+\))?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex TotalLine();

    [GeneratedRegex(@"subtotal\s*:?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex Subtotal();

    [GeneratedRegex(@"(?<![a-z])(?:sales )?tax\s*:?\s*" + Money, RegexOptions.IgnoreCase)]
    private static partial Regex Tax();

    [GeneratedRegex(@"\(?https?://\S+\)?|\[\s*\]|\]\(", RegexOptions.IgnoreCase)]
    private static partial Regex Links();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\d{4,}")]
    private static partial Regex LongDigits();

    [GeneratedRegex(@"\s+(?:Rewards|Receipts?|Orders?|Mobile Ordering|Notifications?|Alerts?|Team|Support|Customer Service|no-?reply|\.com)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex SenderNoise();
}
