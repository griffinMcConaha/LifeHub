using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>
/// One shared copy of the library snapshot for the whole app. Every page, the palette and the API
/// read the same snapshot instead of each loading the collection again, and requests that arrive
/// while it loads wait for that one load. Any write to a MediaVault table (or to app settings, for
/// the collection target) moves <see cref="Version"/> on, so the next read loads fresh data.
/// <see cref="LibraryCacheInterceptor"/> sees every write EF sends, including ExecuteUpdate,
/// ExecuteDelete and raw SQL, so no caller has to remember to invalidate.
/// </summary>
/// <remarks>
/// The snapshot is shared, so callers must treat it as read-only. <see cref="MaxAge"/> is a safety
/// net for writes made outside this process (a restore, or psql).
/// </remarks>
public sealed class LibraryCache(TimeProvider clock)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private long _version;
    private Entry? _entry;

    private sealed record Entry(long Version, DateTimeOffset StartedAt, Task<LibrarySnapshot> Load);

    /// <summary>Moves on with every library write; a snapshot is only reused for the version it was loaded at.</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>How many times a snapshot has been loaded (for tests and diagnostics).</summary>
    public int Loads { get; private set; }

    public void Invalidate() => Interlocked.Increment(ref _version);

    public Task<LibrarySnapshot> GetAsync(Func<CancellationToken, Task<LibrarySnapshot>> load, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(load);
        Task<LibrarySnapshot> task;
        lock (_gate)
        {
            var version = Version;
            var now = clock.GetUtcNow();
            if (_entry is not { } entry || entry.Version != version || now - entry.StartedAt > MaxAge
                || entry.Load.IsFaulted || entry.Load.IsCanceled)
            {
                // The load is shared, so one caller giving up must not cancel it for the others.
                entry = new Entry(version, now, Task.Run(() => load(CancellationToken.None), CancellationToken.None));
                _entry = entry;
                Loads++;
            }
            task = entry.Load;
        }
        return task.WaitAsync(cancellationToken);
    }
}

/// <summary>
/// Moves <see cref="LibraryCache"/> on whenever EF writes to a MediaVault table. It runs after the
/// command, and again when a transaction that wrote commits, so a snapshot loaded in between (which
/// can't see the uncommitted rows) is not kept.
/// </summary>
public sealed partial class LibraryCacheInterceptor(LibraryCache cache) : DbCommandInterceptor, IDbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, object> _wroteInTransaction = [];

    /// <summary>True for SQL that changes a MediaVault table or app settings.</summary>
    public static bool IsLibraryWrite(string? sql) =>
        !string.IsNullOrEmpty(sql) && LibraryTable().IsMatch(sql) && WriteVerb().IsMatch(sql);

    [GeneratedRegex(@"\b(mv_\w+|app_settings)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LibraryTable();

    [GeneratedRegex(@"\b(INSERT|UPDATE|DELETE|MERGE|TRUNCATE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WriteVerb();

    private void Seen(DbCommand command, DbContext? context)
    {
        if (!IsLibraryWrite(command.CommandText)) return;
        cache.Invalidate();
        if (context is not null && command.Transaction is not null) _wroteInTransaction.AddOrUpdate(context, this);
    }

    private void Committed(DbContext? context)
    {
        if (context is not null && _wroteInTransaction.Remove(context)) cache.Invalidate();
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Seen(command, eventData.Context);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Seen(command, eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Seen(command, eventData.Context);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Seen(command, eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Seen(command, eventData.Context);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Seen(command, eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Committed(eventData.Context);

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Committed(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (eventData.Context is not null) _wroteInTransaction.Remove(eventData.Context);
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null) _wroteInTransaction.Remove(eventData.Context);
        return Task.CompletedTask;
    }
}
