using System.Globalization;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Platform;

/// <summary>Owner-editable settings and the backup trigger.</summary>
public sealed class PlatformSettings(IDbContextFactory<LifeHubDbContext> dbFactory, IOptions<LifeHubOptions> options, TimeProvider clock)
{
    /// <summary>File the backup container watches for; its contents are the request time (UTC, ISO 8601).</summary>
    public const string BackupTriggerFile = "backup-requested";

    public const int MaxCollectionTarget = 100_000;

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.AppSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else row.Value = value;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.AppSettings.Where(s => s.Key == key).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Sets the Bulk add target. Returns false (and changes nothing) for a value outside 1–100,000.</summary>
    public async Task<bool> SetCollectionTargetAsync(int target, CancellationToken cancellationToken = default)
    {
        if (target is < 1 or > MaxCollectionTarget) return false;
        await SetAsync(SettingKeys.CollectionTarget, target.ToString(CultureInfo.InvariantCulture), cancellationToken);
        return true;
    }

    public async Task<bool> GetPushToDiscogsAsync(CancellationToken cancellationToken = default) =>
        bool.TryParse(await GetAsync(SettingKeys.PushToDiscogs, cancellationToken), out var on) && on;

    public Task SetPushToDiscogsAsync(bool on, CancellationToken cancellationToken = default) =>
        SetAsync(SettingKeys.PushToDiscogs, on ? "true" : "false", cancellationToken);

    public async Task<DateTime?> GetDateAsync(string key, CancellationToken cancellationToken = default) =>
        DateTime.TryParse(await GetAsync(key, cancellationToken), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    public async Task<IReadOnlyList<BackupRun>> RecentBackupsAsync(int count = 5, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.BackupRuns.OrderByDescending(b => b.StartedAt).Take(count).AsNoTracking().ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Asks the backup container for a run now by dropping a trigger file in the shared data volume.
    /// The app never runs pg_dump itself; the job records the result in BackupRuns.
    /// </summary>
    public async Task<DateTime> RequestBackupAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stamp = now.ToString("O", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(options.Value.StoragePath);
        await File.WriteAllTextAsync(Path.Combine(options.Value.StoragePath, BackupTriggerFile), stamp, cancellationToken);
        await SetAsync(SettingKeys.BackupRequestedAt, stamp, cancellationToken);
        return now;
    }
}
