namespace LifeHub.Infrastructure.Mail;

/// <summary>
/// "Mail:Imap" configuration: the owner's Gmail over IMAP with an app password (decision 078).
/// The password is a server secret (Docker secret Mail__Imap__AppPassword), never in the repo or the browser.
/// </summary>
public sealed class MailOptions
{
    public const string SectionName = "Mail:Imap";

    public string Host { get; set; } = "imap.gmail.com";
    public int Port { get; set; } = 993;

    /// <summary>The Gmail address to read.</summary>
    public string? User { get; set; }

    /// <summary>A Google app password (16 letters), made at myaccount.google.com/apppasswords. Needs 2-Step Verification.</summary>
    public string? AppPassword { get; set; }

    /// <summary>The longest a mailbox read may take before it gives up.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The most characters of a body kept in memory for a reader.</summary>
    public int MaxBodyChars { get; set; } = 20_000;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(User) && !string.IsNullOrWhiteSpace(AppPassword);
}
