using LifeHub.Core.Mail;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace LifeHub.Infrastructure.Mail;

/// <summary>
/// The owner's Gmail, read over IMAP. Read only: All Mail is opened with EXAMINE, so nothing is
/// marked read, moved, labelled or deleted. The search is Gmail's own (X-GM-RAW), so callers use
/// the same words as Gmail's search box. Bodies are turned into plain text and held in memory only.
/// </summary>
public sealed partial class ImapMailbox(MailOptions options, ILogger<ImapMailbox> logger) : IMailbox
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsConfigured => options.IsConfigured;

    public string Name => $"Gmail ({options.User})";

    public async Task<MailReadResult> SearchAsync(string gmailQuery, int max, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured) return MailReadResult.Failed("Mail isn't set up. Set Mail:Imap:User and Mail:Imap:AppPassword on the server.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Timeout);
        var ct = deadline.Token;
        // One connection at a time: Gmail limits how many a user may have open.
        await _gate.WaitAsync(ct);
        try
        {
            using var client = new ImapClient { Timeout = (int)options.Timeout.TotalMilliseconds };
            await client.ConnectAsync(options.Host, options.Port, SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(options.User!, options.AppPassword!.Replace(" ", "", StringComparison.Ordinal), ct);
            var all = client.GetFolder(SpecialFolder.All) ?? client.Inbox;
            await all.OpenAsync(FolderAccess.ReadOnly, ct);
            var uids = client.Capabilities.Contains(ImapCapability.GMailExt1)
                ? await all.SearchAsync(SearchQuery.GMailRawSearch(gmailQuery), ct)
                : await all.SearchAsync(SearchQuery.DeliveredAfter(DateTime.UtcNow.AddDays(-14)), ct);
            var messages = new List<MailMessage>();
            foreach (var uid in uids.Reverse().Take(Math.Clamp(max, 1, 500)))
            {
                var mime = await all.GetMessageAsync(uid, ct);
                messages.Add(ToMessage(mime, uid));
            }
            await client.DisconnectAsync(true, ct);
            return new MailReadResult(messages, null);
        }
        catch (AuthenticationException)
        {
            LogFailed(logger, "authentication");
            return MailReadResult.Failed("Gmail didn't accept the app password. Make a new one at myaccount.google.com/apppasswords and set Mail:Imap:AppPassword.");
        }
        catch (Exception e) when (e is ImapCommandException or ImapProtocolException or IOException or System.Net.Sockets.SocketException or ServiceNotConnectedException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Never log message contents: only that the read failed and how.
            LogFailed(logger, e.GetType().Name);
            return MailReadResult.Failed("Couldn't read Gmail just now. LifeHub will try again at the next check.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private MailMessage ToMessage(MimeMessage mime, UniqueId uid)
    {
        var from = mime.From.Mailboxes.FirstOrDefault();
        var text = mime.TextBody;
        if (string.IsNullOrWhiteSpace(text) && mime.HtmlBody is { } html) text = HtmlText.ToPlain(html);
        text ??= "";
        if (text.Length > options.MaxBodyChars) text = text[..options.MaxBodyChars];
        // Gmail's own message id is stable across folders; the Message-Id header is the fallback.
        var id = mime.MessageId is { Length: > 0 } mid ? mid : uid.ToString();
        return new MailMessage(id, mime.Date, from?.Address ?? "", from?.Name, mime.Subject ?? "", text);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading mail failed ({Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}

/// <summary>HTML mail to plain text: tags dropped, block ends kept as line breaks, entities decoded.</summary>
internal static partial class HtmlText
{
    public static string ToPlain(string html)
    {
        var s = Hidden().Replace(html, " ");
        s = Breaks().Replace(s, "\n");
        s = Tags().Replace(s, " ");
        s = System.Net.WebUtility.HtmlDecode(s);
        s = Blank().Replace(s, "\n");
        return s.Trim();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"<(script|style|head)[\s\S]*?</\1>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Hidden();

    [System.Text.RegularExpressions.GeneratedRegex(@"<\s*(br|/p|/div|/tr|/li|/h\d|/td)\b[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Breaks();

    [System.Text.RegularExpressions.GeneratedRegex(@"<[^>]+>")]
    private static partial System.Text.RegularExpressions.Regex Tags();

    [System.Text.RegularExpressions.GeneratedRegex(@"[ \t\u00a0]*\n[\s\u00a0]*")]
    private static partial System.Text.RegularExpressions.Regex Blank();
}
