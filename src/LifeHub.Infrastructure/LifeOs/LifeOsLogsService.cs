using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>People, Journal and Study (decision 046). Each call is its own short unit of work.</summary>
public sealed class LifeOsLogsService(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    private static string Text(string value, int max) { var t = value.Trim(); return t.Length <= max ? t : t[..max]; }
    private static string? Optional(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : Text(value, max);

    /// <summary>People, waiting tasks, decisions, wins and cards in one read, for Today, the bell, the digest and Ask.</summary>
    public async Task<LifeOsLogData> DataAsync(CancellationToken ct = default) => new(
        await ConnectionsAsync(ct),
        await WaitingTasksAsync(ct),
        await DecisionsAsync(ct),
        await WinsAsync(ct),
        await CardsAsync(ct));

    public async Task<LogNudges> NudgesAsync(CancellationToken ct = default) => LifeOsLogs.Nudges(await DataAsync(ct), Today);

    // ---------- People ----------

    public async Task<List<Connection>> ConnectionsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Connections.AsNoTracking().Where(c => !c.Archived).ToListAsync(ct);
    }

    /// <summary>Open tasks that are waiting on someone.</summary>
    public async Task<List<LifeTask>> WaitingTasksAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LifeTasks.AsNoTracking()
            .Where(t => t.State != TaskState.Done && t.State != TaskState.Dropped && (t.State == TaskState.Waiting || t.WaitingOn != null))
            .ToListAsync(ct);
    }

    public async Task<Connection> AddConnectionAsync(string name, string? context, int? everyDays, DateOnly? lastContact, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = new Connection { Name = Text(name, 200), Context = Optional(context, 300), EveryDays = everyDays is > 0 ? everyDays : null, LastContact = lastContact, CreatedAt = NowUtc };
        db.Connections.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }

    public async Task TalkedAsync(int id, DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Connections.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.LastContact, day), ct);
    }

    public async Task SetCadenceAsync(int id, int? everyDays, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        int? value = everyDays is > 0 ? everyDays : null;
        await db.Connections.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.EveryDays, value), ct);
    }

    public async Task ArchiveConnectionAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Connections.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Archived, true), ct);
    }

    /// <summary>A follow-up for something you're waiting on: a task planned for today.</summary>
    public async Task<LifeTask> FollowUpAsync(LifeTask waiting, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var who = string.IsNullOrWhiteSpace(waiting.WaitingOn) ? "them" : waiting.WaitingOn.Trim();
        var task = new LifeTask
        {
            Title = Text($"Follow up with {who}: {waiting.Title}", 300), State = TaskState.Next, PlannedFor = Today,
            EstimateMinutes = 5, Area = waiting.Area, CreatedAt = NowUtc,
        };
        db.LifeTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task;
    }

    // ---------- Journal: decisions ----------

    public async Task<List<DecisionEntry>> DecisionsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Decisions.AsNoTracking().OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).ToListAsync(ct);
    }

    public async Task<DecisionEntry> AddDecisionAsync(string title, string? why, string? expected, DateOnly? reviewOn, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var d = new DecisionEntry { Date = Today, Title = Text(title, 300), Why = Optional(why, 4000), Expected = Optional(expected, 2000), ReviewOn = reviewOn, CreatedAt = NowUtc };
        db.Decisions.Add(d);
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task ReviewDecisionAsync(int id, DecisionVerdict verdict, string? outcome, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var d = await db.Decisions.FindAsync([id], ct) ?? throw new InvalidOperationException($"Decision {id} does not exist.");
        d.Verdict = verdict;
        d.Outcome = Optional(outcome, 4000);
        d.ReviewedAt = NowUtc;
        await db.SaveChangesAsync(ct);
    }

    public async Task PostponeReviewAsync(int id, int days, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var on = Today.AddDays(days);
        await db.Decisions.Where(d => d.Id == id).ExecuteUpdateAsync(s => s.SetProperty(d => d.ReviewOn, on), ct);
    }

    // ---------- Journal: wins ----------

    public async Task<List<WorkWin>> WinsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.WorkWins.AsNoTracking().OrderByDescending(w => w.Date).ThenByDescending(w => w.Id).ToListAsync(ct);
    }

    public async Task<WorkWin> AddWinAsync(string title, string? impact, string? tag, DateOnly? date, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var w = new WorkWin { Date = date ?? Today, Title = Text(title, 500), Impact = Optional(impact, 2000), Tag = Optional(tag, 100), CreatedAt = NowUtc };
        db.WorkWins.Add(w);
        await db.SaveChangesAsync(ct);
        return w;
    }

    public async Task DeleteWinAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.WorkWins.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
    }

    // ---------- Study ----------

    public async Task<List<StudyCard>> CardsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.StudyCards.AsNoTracking().OrderBy(c => c.Deck).ThenBy(c => c.DueOn).ThenBy(c => c.Id).ToListAsync(ct);
    }

    /// <summary>A new card is due today, so it can be learned straight away.</summary>
    public async Task<StudyCard> AddCardAsync(string deck, string front, string back, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = new StudyCard { Deck = Text(deck, 100), Front = Text(front, 2000), Back = Text(back, 4000), Box = 1, DueOn = Today, CreatedAt = NowUtc };
        db.StudyCards.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }

    public async Task<StudyCard> AnswerAsync(int id, bool gotIt, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var card = await db.StudyCards.FindAsync([id], ct) ?? throw new InvalidOperationException($"Card {id} does not exist.");
        LifeOsLogs.Answer(card, gotIt, Today);
        await db.SaveChangesAsync(ct);
        return card;
    }

    public async Task DeleteCardAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.StudyCards.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
    }
}
