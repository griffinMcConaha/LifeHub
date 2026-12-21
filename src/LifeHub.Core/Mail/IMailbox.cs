namespace LifeHub.Core.Mail;

/// <summary>
/// One email as LifeHub sees it: who sent it, when, its subject and its plain-text body (links
/// removed, length capped). Held in memory while a feature reads it; the link itself stores nothing.
/// </summary>
public sealed record MailMessage(string Id, DateTimeOffset Date, string FromAddress, string? FromName, string Subject, string Text);

/// <summary>What a search returned, or why it couldn't run. Never throws for a mail problem.</summary>
public sealed record MailReadResult(IReadOnlyList<MailMessage> Messages, string? Problem)
{
    public bool Ok => Problem is null;

    public static MailReadResult Failed(string problem) => new([], problem);
}

/// <summary>
/// The owner's mailbox, read only. One link for every LifeHub feature that reads mail (decision 078),
/// so there is one setup step and one place that decides what is fetched.
/// </summary>
public interface IMailbox
{
    /// <summary>False when no mailbox is set up; <see cref="SearchAsync"/> then returns a problem.</summary>
    bool IsConfigured { get; }

    /// <summary>"Gmail (you@gmail.com)", or "Sample mail" in the demo.</summary>
    string Name { get; }

    /// <summary>
    /// Messages matching a Gmail search (the same words as Gmail's search box, e.g.
    /// "category:purchases newer_than:3d"), newest first, at most <paramref name="max"/>.
    /// </summary>
    Task<MailReadResult> SearchAsync(string gmailQuery, int max, CancellationToken cancellationToken);
}
