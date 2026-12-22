using System.Globalization;
using LifeHub.Core.Common;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using Microsoft.Extensions.Options;
using MudBlazor;

namespace LifeHub.Web.Shell;

/// <summary>Backups and the price check: only things that need the owner to look.</summary>
public sealed class PlatformNotificationSource(PlatformSettings settings, IOptions<LifeHubOptions> options, IHostEnvironment environment, TimeProvider clock) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken)
    {
        if (options.Value.Demo) return [];
        var backups = await settings.RecentBackupsAsync(1, cancellationToken);
        var priceStatus = await settings.GetAsync(SettingKeys.PriceRefreshStatus, cancellationToken);
        var priceRun = await settings.GetDateAsync(SettingKeys.PriceRefreshLastRun, cancellationToken);
        return Build(backups, clock.GetUtcNow().UtcDateTime, clock.LocalTimeZone, expectBackups: environment.IsProduction(), priceStatus, priceRun);
    }

    /// <param name="expectBackups">
    /// On a real server a backup job should exist, so "none yet" is worth saying; on a laptop
    /// running the app from source it would nag forever.
    /// </param>
    public static IReadOnlyList<ShellNotification> Build(IReadOnlyList<BackupRun> recent, DateTime nowUtc, TimeZoneInfo zone, bool expectBackups, string? priceStatus, DateTime? priceRunUtc)
    {
        var list = new List<ShellNotification>();
        switch (BackupHealth.Of(recent, nowUtc))
        {
            case BackupState.Failed:
                list.Add(new("Last backup failed", $"{When(recent[0].StartedAt, nowUtc, zone)}. The app's data is unaffected, but no new backup copy was made.", Icons.Material.Rounded.ErrorOutline, "/settings/backups"));
                break;
            case BackupState.Overdue:
                var days = (int)Math.Round((nowUtc - (recent[0].FinishedAt ?? recent[0].StartedAt)).TotalDays);
                list.Add(new("Backups are overdue", $"Last one {days} {(days == 1 ? "day" : "days")} ago. Is the backup job running?", Icons.Material.Rounded.Schedule, "/settings/backups"));
                break;
            case BackupState.NoneYet when expectBackups:
                list.Add(new("No backups yet", "Start the backup job, or press Back up now.", Icons.Material.Rounded.Backup, "/settings/backups"));
                break;
        }

        // Only the latest run, and only while it's recent enough to act on.
        if (priceStatus is not null && priceStatus.Contains("failed", StringComparison.OrdinalIgnoreCase)
            && priceRunUtc is { } run && nowUtc - run < TimeSpan.FromDays(1))
        {
            list.Add(new("Some prices weren't checked", priceStatus + ". They'll be tried again at the next check, within 6 hours.", Icons.Material.Rounded.PriceCheck, "/settings/discogs"));
        }
        return list;
    }

    private static string When(DateTime utc, DateTime nowUtc, TimeZoneInfo zone)
    {
        var at = LocalTime.From(utc, zone);
        return (LocalTime.From(nowUtc, zone).Date - at.Date).Days switch
        {
            0 => "Today " + Clocks.Time(at),
            1 => "Yesterday",
            _ => at.ToString("MMM d", CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>Records saved for later that are waiting for the owner.</summary>
public sealed class MediaVaultNotificationSource(MatchQueue queue) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build((await queue.WaitingAsync(cancellationToken)).Count);

    public static IReadOnlyList<ShellNotification> Build(int waiting) => waiting == 0
        ? []
        : [new(waiting == 1 ? "1 record to match" : $"{waiting} records to match",
               "Saved when nothing matched. Try them again in Match later.",
               Icons.Material.Rounded.PendingActions, "/media/match-later")];
}
