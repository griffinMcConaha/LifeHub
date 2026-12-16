using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights;

/// <summary>Gathers what the insight rules read and leaves out cards the owner put away.</summary>
public sealed class InsightService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    LifeOsService life,
    FinanceStore finance,
    LibraryQueries library,
    IOptions<LifeHubOptions> options,
    TimeProvider clock)
{
    public async Task<InsightInputs> InputsAsync(CancellationToken ct = default)
    {
        var money = await finance.OwnAsync(options.Value.Demo, ct);
        return new InsightInputs(
            life.Today,
            clock.GetUtcNow().UtcDateTime,
            life.Zone,
            await life.TasksAsync(60, ct),
            await life.RecentCheckInsAsync(61, ct),
            await life.HabitsAsync(ct),
            await life.CapacityMinutesAsync(ct),
            money,
            (await library.LoadAsync(ct)).Tiles);
    }

    public async Task<(IReadOnlyList<InsightCard> Cards, int Dismissed)> CardsAsync(CancellationToken ct = default)
    {
        var all = InsightRules.All(await InputsAsync(ct));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var keys = all.Select(c => c.Key).ToList();
        var hidden = (await db.DismissedInsights.AsNoTracking().Where(d => keys.Contains(d.Key)).Select(d => d.Key).ToListAsync(ct)).ToHashSet();
        return ([.. all.Where(c => !hidden.Contains(c.Key))], hidden.Count);
    }

    public async Task DismissAsync(string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > 200) return;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.DismissedInsights.AnyAsync(d => d.Key == key, ct)) return;
        db.DismissedInsights.Add(new DismissedInsight { Key = key, DismissedAt = clock.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Which of these keys were put away (insight cards and cleared notifications share the list).</summary>
    public async Task<IReadOnlySet<string>> HiddenAsync(IReadOnlyCollection<string> keys, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0) return new HashSet<string>();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.DismissedInsights.AsNoTracking().Where(d => keys.Contains(d.Key)).Select(d => d.Key).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Brings back every card put away; old periods' keys simply never match again.</summary>
    public async Task RestoreAllAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.DismissedInsights.ExecuteDeleteAsync(ct);
    }
}
