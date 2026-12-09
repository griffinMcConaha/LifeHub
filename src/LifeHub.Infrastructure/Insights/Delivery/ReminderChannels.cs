using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights.Delivery;

/// <summary>A message for any channel. <paramref name="Subject"/> replaces the email subject's "Reminder:" line.</summary>
public sealed record ReminderMessage(string Title, string Body, string? Url, string? Subject = null);

/// <summary>One way a reminder can reach the owner outside the app.</summary>
public interface IReminderChannel
{
    string Name { get; }
    bool IsConfigured { get; }
    /// <summary>Where it sends, for Settings (never a secret).</summary>
    string? Target { get; }
    Task SendAsync(ReminderMessage message, CancellationToken ct);
}

/// <summary>Push to the free ntfy app, through JSON publishing so any title survives.</summary>
public sealed class NtfyChannel(IHttpClientFactory http, IOptions<ReminderDeliveryOptions> options) : IReminderChannel
{
    public const string ClientName = "ntfy";
    private NtfyOptions O => options.Value.Ntfy;

    public string Name => "ntfy push";
    public bool IsConfigured => O.IsConfigured;
    public string? Target => IsConfigured ? new Uri(O.Url!).Host : null;

    public async Task SendAsync(ReminderMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!IsConfigured) throw new InvalidOperationException("ntfy isn't set up.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(O.Url!.TrimEnd('/') + "/"))
        {
            Content = JsonContent.Create(new
            {
                topic = O.Topic!.Trim(),
                title = message.Title,
                message = message.Body,
                click = message.Url,
                tags = new[] { "bell" },
            }),
        };
        if (!string.IsNullOrWhiteSpace(O.Token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", O.Token.Trim());
        using var response = await http.CreateClient(ClientName).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"ntfy answered {(int)response.StatusCode}.", null, response.StatusCode);
        }
    }
}

/// <summary>Plain-text email over SMTP with STARTTLS.</summary>
public sealed class EmailChannel(IOptions<ReminderDeliveryOptions> options) : IReminderChannel
{
    private EmailOptions O => options.Value.Email;

    public string Name => "Email";
    public bool IsConfigured => O.IsConfigured;
    public string? Target => IsConfigured ? O.To : null;

    public async Task SendAsync(ReminderMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!IsConfigured) throw new InvalidOperationException("Email isn't set up.");
        using var mail = new MailMessage(O.From!.Trim(), O.To!.Trim())
        {
            Subject = message.Subject ?? "Reminder: " + message.Title,
            Body = message.Body + (message.Url is { } url ? "\n\n" + url : "") + "\n\nSent by your LifeHub.",
            IsBodyHtml = false,
        };
        using var smtp = new SmtpClient(O.Host!.Trim(), O.Port) { EnableSsl = true, DeliveryMethod = SmtpDeliveryMethod.Network };
        if (!string.IsNullOrWhiteSpace(O.Username)) smtp.Credentials = new NetworkCredential(O.Username.Trim(), O.Password);
        await smtp.SendMailAsync(mail, ct);
    }
}
