using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>"LifeOs" configuration.</summary>
public sealed class LifeOsOptions
{
    public const string SectionName = "LifeOs";

    /// <summary>The Command Center backup sheet to import from once. Shared with the same service account as Finance.</summary>
    public string? ImportSpreadsheetId { get; set; }
}

public sealed record ImportResult(int Added, int Skipped, string? Problem);

/// <summary>
/// The one-time Command Center import: read the backup, show the plan, and only on confirmation add
/// the rows it lists. Rows already imported (by record id) are never added twice.
/// </summary>
public sealed partial class PccImporter(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IOptions<LifeOsOptions> options,
    TimeProvider clock,
    ILogger<PccImporter> logger,
    GoogleSheetsClient? sheets = null)
{
    public bool Available => sheets is not null && !string.IsNullOrWhiteSpace(options.Value.ImportSpreadsheetId);

    public string? ServiceAccountEmail => sheets?.ServiceAccountEmail;

    public async Task<(PccImportPlan? Plan, string? Problem)> PreviewAsync(CancellationToken ct = default)
    {
        if (!Available) return (null, "No backup sheet is set up for importing.");
        try
        {
            var id = options.Value.ImportSpreadsheetId!;
            var tabs = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(await sheets!.BatchGetAsync(id, PccImport.Ranges, ct), StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var (tab, grid) in await sheets.BatchGetAsync(id, PccImport.OptionalRanges, ct)) tabs[tab] = grid;
            }
            catch (SheetsException ex)
            {
                // An older backup without Waiting On or Decision Log: import the rest.
                LogOptionalMissing(logger, ex.Status);
            }
            return (PccImport.Plan(tabs, await KeysAsync(ct), clock.GetUtcNow().UtcDateTime), null);
        }
        catch (SheetsException ex)
        {
            LogFailed(logger, ex.GetType().Name, ex.Status);
            return (null, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            LogFailed(logger, ex.GetType().Name, (int?)ex.StatusCode ?? 0);
            return (null, "Couldn't reach Google Sheets. Try again in a minute.");
        }
    }

    /// <summary>Adds exactly what the plan lists, in one transaction.</summary>
    public async Task<ImportResult> ImportAsync(PccImportPlan plan, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // A key seen since the preview (a second tab, a double click) is skipped, not doubled.
        var existing = await KeysAsync(db, ct);
        var skipped = 0;
        bool New(string? key)
        {
            if (key is null || existing.Add(key)) return true;
            skipped++;
            return false;
        }

        var projects = plan.Projects.Where(p => New(p.ImportKey)).ToList();
        db.Projects.AddRange(projects);
        await db.SaveChangesAsync(ct);

        var projectIds = await db.Projects.Where(p => p.ImportKey != null).ToDictionaryAsync(p => p.ImportKey!, p => p.Id, ct);
        foreach (var s in plan.Steps.Where(s => New(s.Step.ImportKey)))
        {
            if (!projectIds.TryGetValue(s.ProjectKey, out var id)) { skipped++; continue; }
            s.Step.ProjectId = id;
            db.ProjectSteps.Add(s.Step);
        }
        db.LifeTasks.AddRange(plan.Tasks.Where(t => New(t.ImportKey)));
        db.Goals.AddRange(plan.Goals.Where(g => New(g.ImportKey)));
        db.ScheduleBlocks.AddRange(plan.Blocks.Where(b => New(b.ImportKey)));
        db.LifeTasks.AddRange(plan.Waiting.Where(t => New(t.ImportKey)));
        db.Decisions.AddRange(plan.Decisions.Where(d => New(d.ImportKey)));

        // One check-in a day: a day that already has one keeps it.
        var days = (await db.CheckIns.Select(c => c.Date).ToListAsync(ct)).ToHashSet();
        foreach (var c in plan.CheckIns.Where(c => New(c.ImportKey)))
        {
            if (days.Add(c.Date)) db.CheckIns.Add(c);
            else skipped++;
        }

        var added = db.ChangeTracker.Entries().Count(e => e.State == EntityState.Added) + projects.Count;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        LogImported(logger, added, skipped);
        return new(added, skipped, null);
    }

    private async Task<HashSet<string>> KeysAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await KeysAsync(db, ct);
    }

    private static async Task<HashSet<string>> KeysAsync(LifeHubDbContext db, CancellationToken ct)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        keys.UnionWith(await db.LifeTasks.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.Projects.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.ProjectSteps.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.Goals.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.ScheduleBlocks.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.CheckIns.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        keys.UnionWith(await db.Decisions.Where(x => x.ImportKey != null).Select(x => x.ImportKey!).ToListAsync(ct));
        return keys;
    }

    // Counts and error types only: never titles, notes or anything else from the rows.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Command Center import read failed: {Error} ({Status})")]
    private static partial void LogFailed(ILogger logger, string error, int status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Command Center import: Waiting On and Decision Log tabs not read ({Status})")]
    private static partial void LogOptionalMissing(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Command Center import: {Added} added, {Skipped} skipped")]
    private static partial void LogImported(ILogger logger, int added, int skipped);
}
