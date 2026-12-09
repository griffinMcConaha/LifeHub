namespace LifeHub.Web.Shell;

public sealed record ShellNotification(string Title, string Detail, string Icon, string Href);

/// <summary>Modules contribute items to the top-bar notifications panel.</summary>
public interface INotificationSource
{
    Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken);
}
