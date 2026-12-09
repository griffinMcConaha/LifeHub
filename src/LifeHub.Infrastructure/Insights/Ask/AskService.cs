using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Options;
using LifeHub.Core.Finance;

namespace LifeHub.Infrastructure.Insights.Ask;

/// <summary>One answered question: what it was taken to mean, the answer, and who read it.</summary>
public sealed record AskResult(string Question, AskRequest Request, AskAnswer Answer, bool ByModel);

/// <summary>
/// Answers questions about the owner's own data. A local model (if set up, and never in the demo)
/// or the built-in rules decide which read-only query fits; LifeHub runs it and writes the answer.
/// Drafts are only saved through <see cref="SaveDraftAsync"/>, after the owner confirms.
/// </summary>
public sealed class AskService(
    OllamaInterpreter model,
    LifeOsService life,
    ReminderService reminders,
    FinanceStore finance,
    LibraryQueries library,
    IOptions<LifeHubOptions> options)
{
    public const int MaxQuestionLength = 500;

    /// <summary>True when a local model reads questions; false means the built-in rules do.</summary>
    public bool UsesModel => model.IsConfigured && !options.Value.Demo;
    public string ModelName => model.Model;

    public async Task<AskResult> AskAsync(string question, CancellationToken ct = default)
    {
        var q = (question ?? "").Trim();
        if (q.Length > MaxQuestionLength) q = q[..MaxQuestionLength];

        var money = await finance.OwnAsync(options.Value.Demo, ct);
        var (context, tiles) = await ContextAsync(money, ct);

        var rules = AskRules.Parse(q, context);
        AskRequest? fromModel = null;
        if (UsesModel && q.Length > 0) fromModel = await model.InterpretAsync(q, context, ct);
        // The model reads more phrasings; the rules catch what it shrugs at.
        var byModel = fromModel is not null && !(fromModel.Tool == AskTool.Help && rules.Tool != AskTool.Help);
        var request = byModel ? fromModel! : rules;

        var data = await DataAsync(request.Tool, request.Range, money, tiles, ct);
        return new AskResult(q, request, AskAnswers.Answer(request, data), byModel);
    }

    /// <summary>Whether the local model is set up and ready; Off in the demo.</summary>
    public Task<ModelStatus> ModelStatusAsync(CancellationToken ct = default) =>
        options.Value.Demo ? Task.FromResult(new ModelStatus(ModelState.Off, model.Model, [])) : model.StatusAsync(ct);

    /// <summary>
    /// Settings' "Try a question": what the model alone makes of a question and how long it took,
    /// with no rules fallback, so the owner can judge the model. Nothing is looked up or saved.
    /// </summary>
    public async Task<(AskRequest? Request, TimeSpan Took)> TryModelAsync(string question, CancellationToken ct = default)
    {
        if (!UsesModel) return (null, TimeSpan.Zero);
        var q = (question ?? "").Trim();
        if (q.Length == 0) return (null, TimeSpan.Zero);
        if (q.Length > MaxQuestionLength) q = q[..MaxQuestionLength];
        var context = await ContextAsync(await finance.OwnAsync(options.Value.Demo, ct), ct);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var request = await model.InterpretAsync(q, context.Context, ct);
        return (request, watch.Elapsed);
    }

    /// <summary>Saves a draft the owner has checked. The only write Ask can make.</summary>
    public async Task<string> SaveDraftAsync(AskDraft draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var title = draft.Title.Trim();
        if (title.Length == 0) throw new ArgumentException("A title is needed.", nameof(draft));
        if (draft.Kind == AskDraftKind.Task)
        {
            await life.AddTaskAsync(title, null, draft.Date, ct: ct);
            return draft.Date is { } d ? $"Task saved, planned for {d:ddd MMM d}." : "Task saved to your inbox.";
        }
        var day = draft.Date ?? reminders.Today;
        await reminders.AddAsync(new ReminderInput(title, day, draft.Time, ReminderRepeat.None, null, null), ct);
        return $"Reminder saved for {day:ddd MMM d}{(draft.Time is { } t ? $" at {t:h:mm tt}" : "")}.";
    }

    /// <summary>The names a question can mention: budget categories and the library's artists.</summary>
    private async Task<(AskContext Context, IReadOnlyList<Core.MediaVault.Services.LibraryTile> Tiles)> ContextAsync(FinanceSnapshot? money, CancellationToken ct)
    {
        var tiles = (await library.LoadAsync(ct)).Tiles;
        var context = new AskContext(life.Today,
            money is null ? [] : FinanceViews.Categories(money),
            [.. tiles.Select(t => t.Primary.ArtistDisplay).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase)]);
        return (context, tiles);
    }

    private async Task<AskData> DataAsync(AskTool tool, AskRange? range, FinanceSnapshot? money, IReadOnlyList<Core.MediaVault.Services.LibraryTile> tiles, CancellationToken ct)
    {
        var data = new AskData(life.Today, reminders.NowLocal, life.Zone);
        return tool switch
        {
            AskTool.Spending or AskTool.NetWorth or AskTool.Bills => data with { Finance = money },
            AskTool.TasksDue => data with { Tasks = await life.TasksAsync(0, ct) },
            AskTool.Sleep => data with
            {
                CheckIns = await life.RecentCheckInsAsync(Math.Clamp(life.Today.DayNumber - (range?.From ?? life.Today.AddDays(-8)).DayNumber + 1, 1, 800), ct),
            },
            AskTool.Reminders => data with { Reminders = await reminders.OpenAsync(ct) },
            AskTool.Plays => data with { Library = tiles },
            _ => data,
        };
    }
}
