namespace LifeHub.Infrastructure.Insights.Delivery;

/// <summary>
/// Optional ways reminders leave the app, bound from the "Reminders" section. Each is off until
/// its required values are set. The ntfy token and SMTP password are Docker secrets.
/// </summary>
public sealed class ReminderDeliveryOptions
{
    public const string SectionName = "Reminders";

    /// <summary>Used to build links back into LifeHub, e.g. https://my-lifehub.duckdns.org.</summary>
    public string? PublicUrl { get; set; }

    public NtfyOptions Ntfy { get; set; } = new();
    public EmailOptions Email { get; set; } = new();

    /// <summary>A link into LifeHub for a page path, or null when the public address isn't known.</summary>
    public string? LinkFor(string path) =>
        string.IsNullOrWhiteSpace(PublicUrl) || !Uri.TryCreate(PublicUrl, UriKind.Absolute, out var root) || root.Scheme != Uri.UriSchemeHttps
            ? null
            : new Uri(root, path).ToString();
}

public sealed class NtfyOptions
{
    /// <summary>Server address: your own (recommended) or https://ntfy.sh.</summary>
    public string? Url { get; set; }
    /// <summary>The topic you subscribe to in the ntfy app. On a public server, make it long and unguessable.</summary>
    public string? Topic { get; set; }
    /// <summary>Access token for a protected topic (Docker secret Reminders__Ntfy__Token). Optional.</summary>
    public string? Token { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Topic)
        && Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;
}

public sealed class EmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    /// <summary>SMTP password or app password (Docker secret Reminders__Email__Password).</summary>
    public string? Password { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(To);
}
