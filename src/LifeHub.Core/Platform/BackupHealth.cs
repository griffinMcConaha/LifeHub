namespace LifeHub.Core.Platform;

public enum BackupState
{
    NoneYet,
    Running,
    Failed,
    Overdue,
    Healthy,
}

/// <summary>One rule for "are backups OK?", shared by Settings and the notifications.</summary>
public static class BackupHealth
{
    /// <summary>Nightly backups plus a margin for a late or slow run.</summary>
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(36);

    /// <param name="recent">Newest first.</param>
    public static BackupState Of(IReadOnlyList<BackupRun> recent, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(recent);
        var last = recent.Count > 0 ? recent[0] : null;
        if (last is null) return BackupState.NoneYet;
        if (last.Status == BackupStatus.Running) return BackupState.Running;
        if (last.Status == BackupStatus.Failed) return BackupState.Failed;
        return nowUtc - (last.FinishedAt ?? last.StartedAt) > OverdueAfter ? BackupState.Overdue : BackupState.Healthy;
    }
}
