using System.Globalization;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.LifeOs;

/// <summary>Finds open tasks, projects and goals from the command palette.</summary>
public sealed class LifeOsPaletteProvider(LifeOsService life) : IPaletteProvider
{
    public const string TasksGroup = "Tasks";
    public const string PlansGroup = "Projects and goals";
    private const int Limit = 6;
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public async Task<IReadOnlyList<PaletteItem>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var words = PaletteSearch.Words(query);
        if (words.Length == 0) return [];
        return Find(await life.TasksAsync(0, cancellationToken), await life.ProjectsAsync(cancellationToken), await life.GoalsAsync(cancellationToken), life.Today, query);
    }

    public static IReadOnlyList<PaletteItem> Find(IEnumerable<LifeTask> tasks, IEnumerable<Project> projects, IEnumerable<Goal> goals, DateOnly today, string query)
    {
        var words = PaletteSearch.Words(query);
        if (words.Length == 0) return [];
        var items = new List<PaletteItem>();

        foreach (var t in tasks.Where(t => t.IsOpen)
                     .Where(t => PaletteSearch.Matches(PaletteSearch.Hay(t.Title, t.Area, t.Project?.Name, t.Notes), words))
                     .OrderBy(t => t.DueDate ?? t.PlannedFor ?? DateOnly.MaxValue).Take(Limit))
        {
            items.Add(new($"lo-task-{t.Id}", TasksGroup, t.Title, Icons.Material.Rounded.TaskAlt,
                Href: t.PlannedFor == today || t.DueDate <= today ? "/lifeos" : "/lifeos/board",
                Subtitle: TaskSubtitle(t, today), Keywords: PaletteSearch.Hay(t.Area, t.Project?.Name)));
        }

        var plans = projects.Where(p => p.State is not (ProjectState.Done or ProjectState.Dropped))
            .Where(p => PaletteSearch.Matches(PaletteSearch.Hay(p.Name, p.Area, p.Outcome), words))
            .Select(p => new PaletteItem($"lo-project-{p.Id}", PlansGroup, p.Name, Icons.Material.Rounded.Flag,
                Href: "/lifeos/goals", Subtitle: p.Area is null ? "Project" : $"Project in {p.Area}", Keywords: p.Outcome))
            .Concat(goals.Where(g => PaletteSearch.Matches(PaletteSearch.Hay(g.Name, g.Area), words))
                .Select(g => new PaletteItem($"lo-goal-{g.Id}", PlansGroup, g.Name, Icons.Material.Rounded.TrackChanges,
                    Href: "/lifeos/goals", Subtitle: g.Area is null ? "Goal" : $"Goal in {g.Area}")))
            .Take(Limit);
        items.AddRange(plans);
        return items;
    }

    private static string TaskSubtitle(LifeTask t, DateOnly today)
    {
        var when = t.DueDate is { } d
            ? (d < today ? $"Overdue since {d.ToString("MMM d", Us)}" : d == today ? "Due today" : $"Due {d.ToString("ddd MMM d", Us)}")
            : t.PlannedFor is { } p ? (p == today ? "Planned for today" : $"Planned for {p.ToString("ddd MMM d", Us)}")
            : LifeOsViews.StateLabel(t.State);
        var where = t.Project?.Name ?? t.Area;
        return where is null ? when : $"{when}, {where}";
    }
}
