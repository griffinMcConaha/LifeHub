namespace LifeHub.Core.Insights.Ask;

/// <summary>
/// The read-only questions Ask can answer, plus the two things it can draft. Every answer is worked
/// out by LifeHub's own code from these; a model (when there is one) only picks which one fits.
/// </summary>
public enum AskTool { Help, Spending, NetWorth, Bills, TasksDue, Sleep, Reminders, Plays, DraftTask, DraftReminder }

/// <summary>Inclusive dates and the words used for them in answers ("this month", "last week").</summary>
public sealed record AskRange(DateOnly From, DateOnly To, string Label)
{
    public bool Contains(DateOnly day) => day >= From && day <= To;
    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>A whole calendar month, which spending reads the way the budget sheet does.</summary>
    public bool IsWholeMonth => From.Day == 1 && To == From.AddMonths(1).AddDays(-1);
}

/// <summary>What a question was taken to mean: which query, and its few arguments.</summary>
public sealed record AskRequest(
    AskTool Tool,
    AskRange? Range = null,
    string? Category = null,
    string? Artist = null,
    string? Title = null,
    DateOnly? Date = null,
    TimeOnly? Time = null)
{
    /// <summary>How the question was read, in words, so the owner can see what was looked up.</summary>
    public string Describe() => Tool switch
    {
        AskTool.Spending => "Spending" + (Category is null ? "" : $" on {Category}") + When(),
        AskTool.NetWorth => "Net worth",
        AskTool.Bills => "Bills due" + When(),
        AskTool.TasksDue => "Tasks due or planned" + When(),
        AskTool.Sleep => "Sleep" + When(),
        AskTool.Reminders => "Reminders" + When(),
        AskTool.Plays => "Plays" + (Artist is null ? "" : $" of {Artist}") + (Range is null ? ", all time" : When()),
        AskTool.DraftTask => "A new task to check",
        AskTool.DraftReminder => "A new reminder to check",
        _ => "Not one of the questions I know",
    };

    private string When() => Range is null ? "" : $", {Range.Label}";
}

/// <summary>What Ask knows about the owner's data so names in a question can be matched.</summary>
public sealed record AskContext(DateOnly Today, IReadOnlyList<string> Categories, IReadOnlyList<string> Artists)
{
    public static AskContext Empty(DateOnly today) => new(today, [], []);
}

public enum AskDraftKind { Task, Reminder }

/// <summary>A task or reminder Ask would add. Nothing is saved until the owner confirms it.</summary>
public sealed record AskDraft(AskDraftKind Kind, string Title, DateOnly? Date, TimeOnly? Time);

/// <summary>An answer in plain words, the rows it came from, and where to see them.</summary>
public sealed record AskAnswer(
    string Text,
    IReadOnlyList<string> Details,
    string? Href = null,
    string? LinkText = null,
    AskDraft? Draft = null)
{
    public static AskAnswer Plain(string text, string? href = null, string? linkText = null) => new(text, [], href, linkText);
}
