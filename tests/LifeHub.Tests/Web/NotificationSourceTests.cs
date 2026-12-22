using System.Globalization;
using LifeHub.Core.Platform;
using LifeHub.Web.Shell;

namespace LifeHub.Tests.Web;

public class NotificationSourceTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static BackupRun Run(BackupStatus status, double hoursAgo) => new()
    {
        Destination = "server only",
        Status = status,
        StartedAt = Now.AddHours(-hoursAgo),
        FinishedAt = status == BackupStatus.Running ? null : Now.AddHours(-hoursAgo).AddMinutes(2),
    };

    [Theory]
    [InlineData(BackupStatus.Succeeded, 10, BackupState.Healthy)]
    [InlineData(BackupStatus.Succeeded, 40, BackupState.Overdue)]
    [InlineData(BackupStatus.Failed, 1, BackupState.Failed)]
    [InlineData(BackupStatus.Running, 0.1, BackupState.Running)]
    public void Backup_health(BackupStatus status, double hoursAgo, BackupState expected) =>
        Assert.Equal(expected, BackupHealth.Of([Run(status, hoursAgo)], Now));

    [Fact]
    public void A_healthy_install_has_nothing_to_say()
    {
        Assert.Empty(PlatformNotificationSource.Build([Run(BackupStatus.Succeeded, 10)], Now, Eastern, true, "Checked 85 records", Now.AddDays(-2)));
        Assert.Empty(MediaVaultNotificationSource.Build(0));
    }

    [Fact]
    public void Failed_and_overdue_backups_are_raised_and_link_to_settings()
    {
        var failed = Assert.Single(PlatformNotificationSource.Build([Run(BackupStatus.Failed, 3)], Now, Eastern, true, null, null));
        Assert.Equal("Last backup failed", failed.Title);
        Assert.Equal("/settings/backups", failed.Href);

        var overdue = Assert.Single(PlatformNotificationSource.Build([Run(BackupStatus.Succeeded, 24 * 3)], Now, Eastern, true, null, null));
        Assert.Equal("Backups are overdue", overdue.Title);
        Assert.Contains("3 days ago", overdue.Detail);
    }

    [Theory]
    [InlineData("2026-12-09T12:00", "2026-12-09T09:00", "Today 4:00 AM.")]
    // 9 PM on the 8th in Ohio: already the 9th in UTC, but yesterday to the owner by breakfast.
    [InlineData("2026-12-09T12:00", "2026-12-09T02:00", "Yesterday.")]
    // And that same evening it's still today, though UTC has moved on a day since the 7 PM failure.
    [InlineData("2026-12-09T04:30", "2026-12-08T23:30", "Today 6:30 PM.")]
    [InlineData("2026-12-09T12:00", "2026-12-07T03:00", "Dec 6.")]
    public void A_failed_backup_is_dated_on_the_owners_clock(string now, string startedAt, string expected)
    {
        var started = DateTime.Parse(startedAt, CultureInfo.InvariantCulture);
        var run = new BackupRun { Destination = "server only", Status = BackupStatus.Failed, StartedAt = started, FinishedAt = started };
        var n = Assert.Single(PlatformNotificationSource.Build([run], DateTime.Parse(now, CultureInfo.InvariantCulture), Eastern, true, null, null));
        Assert.StartsWith(expected, n.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("UTC", n.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void No_backups_only_matters_on_a_real_server()
    {
        Assert.Single(PlatformNotificationSource.Build([], Now, Eastern, expectBackups: true, null, null));
        Assert.Empty(PlatformNotificationSource.Build([], Now, Eastern, expectBackups: false, null, null));
    }

    [Fact]
    public void A_partly_failed_price_check_is_raised_until_it_is_stale()
    {
        Assert.Single(PlatformNotificationSource.Build([Run(BackupStatus.Succeeded, 1)], Now, Eastern, true, "Checked 85 records, 3 failed", Now.AddHours(-3)));
        Assert.Empty(PlatformNotificationSource.Build([Run(BackupStatus.Succeeded, 1)], Now, Eastern, true, "Checked 85 records, 3 failed", Now.AddDays(-2)));
    }

    [Theory]
    [InlineData(1, "1 record to match")]
    [InlineData(4, "4 records to match")]
    public void Records_waiting_in_match_later(int waiting, string title)
    {
        var n = Assert.Single(MediaVaultNotificationSource.Build(waiting));
        Assert.Equal(title, n.Title);
        Assert.Equal("/media/match-later", n.Href);
    }
}
