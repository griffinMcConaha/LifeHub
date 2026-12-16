namespace LifeHub.Web.Shell;

public sealed record ShellNotification(string Title, string Detail, string Icon, string Href)
{
    /// <summary>
    /// Identifies this notification as it reads now. Clearing it stores this key, so it stays away
    /// until its text changes (a new count, a new due date), and then shows again.
    /// </summary>
    public string DismissKey => "notif:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Title + "\n" + Detail + "\n" + Href)))[..32];
}

/// <summary>Modules contribute items to the top-bar notifications panel.</summary>
public interface INotificationSource
{
    Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken);
}
