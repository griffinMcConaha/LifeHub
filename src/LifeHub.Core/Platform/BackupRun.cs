namespace LifeHub.Core.Platform;

public enum BackupStatus
{
    Running,
    Succeeded,
    Failed,
}

/// <summary>One nightly (or manual) backup, written by the backup job.</summary>
public class BackupRun
{
    public int Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public long? SizeBytes { get; set; }
    public required string Destination { get; set; }
    public BackupStatus Status { get; set; }
    public string? Error { get; set; }
}
