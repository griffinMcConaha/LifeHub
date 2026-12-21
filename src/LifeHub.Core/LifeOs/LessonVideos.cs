namespace LifeHub.Core.LifeOs;

/// <summary>A video that teaches a lesson's topic. Opened on YouTube, never embedded.</summary>
public sealed record LessonVideo(string Title, string Channel, string Url);

/// <summary>
/// Videos for lessons (decision 077). A few lessons have hand-picked ones: DigiKey's Introduction to
/// RTOS series, which builds FreeRTOS projects on an ESP32 the way the FreeRTOS path does. Every lesson
/// and topic also gets a YouTube search for its title, so nothing goes stale when a video is taken down.
/// </summary>
public static class LessonVideos
{
    public const string SearchBase = "https://www.youtube.com/results?search_query=";

    private static LessonVideo Rtos(int part, string name, string id) =>
        new($"Introduction to RTOS, part {part}: {name}", "DigiKey", "https://www.youtube.com/watch?v=" + id);

    private static readonly LessonVideo GettingStarted = Rtos(2, "Getting started with FreeRTOS", "JIr7Xm_riRs");
    private static readonly LessonVideo Scheduling = Rtos(3, "Task scheduling", "95yUbClyf3E");
    private static readonly LessonVideo Memory = Rtos(4, "Memory management", "Qske3yZRW5I");
    private static readonly LessonVideo Queue = Rtos(5, "Queue", "pHJ3lxOoWeI");
    private static readonly LessonVideo Mutex = Rtos(6, "Mutex", "I55auRpbiTs");
    private static readonly LessonVideo Semaphore = Rtos(7, "Semaphore", "5JcMtbA9QEE");
    private static readonly LessonVideo Timer = Rtos(8, "Software timer", "b1f1Iex0Tso");
    private static readonly LessonVideo Interrupts = Rtos(9, "Hardware interrupts", "qsflCf6ahXU");
    private static readonly LessonVideo Deadlock = Rtos(10, "Deadlock and starvation", "hRsWi4HIENc");
    private static readonly LessonVideo Inversion = Rtos(11, "Priority inversion", "C2xKhxROmhA");
    private static readonly LessonVideo Multicore = Rtos(12, "Multicore systems", "LPSHUcH5aQc");

    /// <summary>Hand-picked videos by lesson key. Keys must exist in a track (a test checks).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<LessonVideo>> ByLesson { get; } =
        new Dictionary<string, IReadOnlyList<LessonVideo>>(StringComparer.Ordinal)
        {
            ["frt-tasks"] = [GettingStarted, Scheduling],
            ["frt-timing"] = [Timer],
            ["frt-queues"] = [Queue],
            ["frt-isr"] = [Interrupts],
            ["frt-sharing"] = [Mutex, Semaphore, Deadlock],
            ["frt-memory"] = [Memory],
            ["rtos-scheduling"] = [Scheduling],
            ["rtos-queues"] = [Queue, Interrupts],
            ["rtos-mutex-vs-semaphore"] = [Mutex, Semaphore],
            ["rtos-priority-inversion"] = [Inversion],
            ["rtos-stack-sizing"] = [Memory],
            ["esp32-dual-core"] = [Multicore],
        };

    /// <summary>The hand-picked videos for a lesson, or none.</summary>
    public static IReadOnlyList<LessonVideo> For(string? lessonKey) =>
        lessonKey is not null && ByLesson.TryGetValue(lessonKey, out var videos) ? videos : [];

    /// <summary>
    /// A YouTube search for the title. Built-in lessons add a word for their field so a search for
    /// "Linker scripts" finds firmware videos, not web ones; your own topics search their title alone.
    /// </summary>
    public static string SearchUrl(string title, string? area = null, bool builtIn = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var query = title.Trim();
        if (builtIn)
        {
            var hint = area is not null && area.Contains("RTOS", StringComparison.OrdinalIgnoreCase) ? "FreeRTOS" : "embedded";
            if (!query.Contains(hint, StringComparison.OrdinalIgnoreCase)) query += " " + hint;
        }
        else if (!string.IsNullOrWhiteSpace(area) && !query.Contains(area.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            query += " " + area.Trim();
        }
        return SearchBase + Uri.EscapeDataString(query);
    }
}
