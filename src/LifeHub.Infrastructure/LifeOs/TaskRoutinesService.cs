using System.Data;
using System.Text.Json;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

public sealed record RoutineAddResult(int Added, int AlreadyAdded, RoutineContext? Review = null);

/// <summary>Owner-selected routine setup. Existing task recurrence supplies successors; no reminder/event is created.</summary>
public sealed class TaskRoutinesService(IDbContextFactory<LifeHubDbContext> factory, LifeOsService life, HomeCareService home)
{
    private readonly SemaphoreSlim _writes = new(1, 1);
    public async Task<RoutineContext> PreviewAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await ContextAsync(db, ct);
    }
    private async Task<RoutineContext> ContextAsync(LifeHubDbContext db, CancellationToken ct)
    {
        var context = await home.PackContextAsync(db, ct);
        var habits = await db.Habits.AsNoTracking().Where(h => !h.Archived)
            .Select(h => new Habit { Id = h.Id, Name = h.Name, Area = h.Area, TargetPerWeek = h.TargetPerWeek }).ToListAsync(ct);
        var raw = await db.AppSettings.AsNoTracking().Where(s => s.Key == StudySessionPlanner.PrefsKey).Select(s => s.Value).FirstOrDefaultAsync(ct);
        var enabled = false;
        if (raw is not null) { try { enabled = JsonSerializer.Deserialize<StudySessionPrefs>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Enabled == true; } catch (JsonException) { } }
        return new(context, enabled, habits);
    }
    public async Task<RoutineAddResult> AddAsync(IReadOnlyList<RoutineSelection> selections, CancellationToken ct = default)
    {
        if (selections.Count is < 1 or > 32 || selections.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count() != selections.Count)
            throw new ArgumentException("Choose 1 to 32 different routines.");
        foreach (var selection in selections)
        {
            _ = TaskRoutines.Find(selection.Key);
            var edit = selection.Edit;
            if (edit.Id is not null || edit.ProjectId is not null || edit.GoalId is not null) throw new ArgumentException("Setup creates new routines; use the task editor for existing tasks.");
            if (edit.Validate().FirstOrDefault() is { } problem) throw new ArgumentException(problem);
            if (!Enum.IsDefined(edit.RepeatUnit) || !Enum.IsDefined(edit.RepeatFrom) || edit.State is not (null or TaskState.Next)) throw new ArgumentException("Choose a valid routine schedule.");
        }
        var drafts = selections.Select(s => (Rule: TaskRoutines.Find(s.Key), s.Edit)).ToList();
        for (var i = 0; i < drafts.Count; i++) for (var j = i + 1; j < drafts.Count; j++)
            if (HomeTaskPacks.Normalize(drafts[i].Edit.Title) == HomeTaskPacks.Normalize(drafts[j].Edit.Title)
                && drafts[i].Rule.Area == drafts[j].Rule.Area) throw new ArgumentException("Two selected routines have the same name in the same area. Keep one.");
        await _writes.WaitAsync(ct);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var context = await ContextAsync(db, ct);
            var pending = new List<RoutineSelection>(); var existing = 0;
            foreach (var selection in selections)
            {
                var matches = TaskRoutines.Matches(TaskRoutines.Find(selection.Key), selection.Edit, context);
                if (matches.Any(m => m.BlocksAddition)) { existing++; continue; }
                if (matches.Any(m => !selection.AcknowledgedMatches.Contains(m.Key, StringComparer.Ordinal))) return new(0, existing, context);
                pending.Add(selection);
            }
            foreach (var selection in pending)
            {
                var rule = TaskRoutines.Find(selection.Key);
                var task = new LifeTask { CreatedAt = life.NowUtc, State = TaskState.Next, ImportKey = rule.ImportKey, Link = rule.Link };
                life.ApplyTaskEdit(task, selection.Edit with { Area = rule.Area, State = TaskState.Next, HomeRoom = rule.Room });
                db.LifeTasks.Add(task);
            }
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(pending.Count, existing);
        }
        finally { _writes.Release(); }
    }
}
