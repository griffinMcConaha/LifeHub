using LifeHub.Core.Calendar;
using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Options;
using LifeHub.Core.Finance;
using LifeHub.Core.LifeOs;

namespace LifeHub.Infrastructure.Insights.Ask;

/// <summary>One answered question: what it was taken to mean, the answer, and who read it.</summary>
public sealed record AskResult(string Question, AskRequest Request, AskAnswer Answer, bool ByModel, bool FollowUp = false);

/// <summary>
/// Answers questions about the owner's own data. The built-in rules decide which read-only query
/// fits, with a local model (if set up, and never in the demo) as backup for what they can't read;
/// LifeHub runs the query and writes the answer.
/// Drafts are only saved through <see cref="SaveDraftAsync"/>, after the owner confirms.
/// </summary>
public sealed class AskService(
    OllamaInterpreter model,
    LifeOsService life,
    ReminderService reminders,
    FinanceStore finance,
    LibraryQueries library,
    IOptions<LifeHubOptions> options,
    LifeOsLogsService? logs = null)
{
    public const int MaxQuestionLength = 500;

    /// <summary>True when a local model reads questions; false means the built-in rules do.</summary>
    public bool UsesModel => model.IsConfigured && !options.Value.Demo;
    public string ModelName => model.Model;

    /// <param name="previous">The last question in the chat, so a follow-up ("and last month?") is read against it.</param>
    public async Task<AskResult> AskAsync(string question, CancellationToken ct = default, AskRequest? previous = null)
    {
        var q = (question ?? "").Trim();
        if (q.Length > MaxQuestionLength) q = q[..MaxQuestionLength];

        var money = await finance.OwnAsync(options.Value.Demo, ct);
        var (context, lib, habits, goals) = await ContextAsync(money, ct);

        var rules = AskRules.Parse(q, context);
        if (rules.Tool == AskTool.Help && previous is not null && AskRules.FollowUp(q, previous, context) is { } followUp)
        {
            var followData = await DataAsync(followUp, money, lib, habits, goals, ct);
            return new AskResult(q, followUp, AskAnswers.Answer(followUp, followData), false, FollowUp: true);
        }
        var loose = AskRules.IsLoose(q, rules);
        var fromModel = UsesModel && q.Length > 0 && (loose || NeedsModel(rules, context)) ? await model.InterpretAsync(q, context, ct) : null;
        var (request, byModel) = Combine(rules, fromModel, loose);

        var data = await DataAsync(request, money, lib, habits, goals, ct);
        return new AskResult(q, request, AskAnswers.Answer(request, data), byModel);
    }

    /// <summary>
    /// Rules first: they are exact about dates, times, comparisons and price limits, and instant. The
    /// model is asked only when the rules can't place the question, placed it on a loose word alone
    /// (<see cref="AskRules.IsLoose"/>), or found a spending question but no budget category or store
    /// in it ("eating out" for Dining Out).
    /// </summary>
    public static bool NeedsModel(AskRequest rules, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(context);
        return rules.Tool == AskTool.Help || (rules.Tool == AskTool.Spending && rules.Category is null && rules.Merchant is null && context.Categories.Count > 0);
    }

    /// <summary>
    /// The request to answer, and whether the model shaped it. The model replaces the rules only
    /// where they found nothing or were unsure (<paramref name="loose"/>); otherwise it can add the
    /// category the rules missed, nothing more.
    /// </summary>
    public static (AskRequest Request, bool ByModel) Combine(AskRequest rules, AskRequest? fromModel, bool loose = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (fromModel is null) return (rules, false);
        // A bare "spending" with no category or period is the small model's guess for anything off-topic.
        var guess = fromModel.Tool == AskTool.Help || (fromModel.Tool == AskTool.Spending && fromModel.Category is null && fromModel.Range is null);
        if (rules.Tool == AskTool.Help) return guess ? (rules, false) : (fromModel, true);
        if (rules.Tool == AskTool.Spending && rules.Category is null && fromModel.Tool == AskTool.Spending && fromModel.Category is { } category)
            return (rules with { Category = category, Unmatched = null }, true);
        // A loosely placed question can be moved to another lookup, but never turned into a draft nobody asked for.
        if (loose && !guess && fromModel.Tool != rules.Tool && fromModel.Tool is not (AskTool.DraftTask or AskTool.DraftReminder)) return (fromModel, true);
        return (rules, false);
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

    /// <summary>The names a question can mention: budget categories, the library's artists, habits and goals.</summary>
    private async Task<(AskContext Context, LibrarySnapshot Library, List<Habit> Habits, List<Goal> Goals)> ContextAsync(FinanceSnapshot? money, CancellationToken ct)
    {
        var lib = await library.LoadAsync(ct);
        var habits = await life.HabitsAsync(ct);
        var goals = await life.GoalsAsync(ct);
        var context = new AskContext(life.Today,
            money is null ? [] : FinanceViews.Categories(money),
            [.. lib.Tiles.Select(t => t.Primary.ArtistDisplay).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. habits.Select(h => h.Name)],
            [.. goals.Select(g => g.Name)],
            money is null ? [] : [.. money.Transactions.Select(t => t.Description).Distinct(StringComparer.OrdinalIgnoreCase)],
            money is null ? [] : [.. money.Accounts.Select(a => a.Name)],
            [.. lib.Tiles.SelectMany(t => t.Genres).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. lib.Tiles.SelectMany(t => t.Releases).Select(r => r.Title).Distinct(StringComparer.OrdinalIgnoreCase)]);
        return (context, lib, habits, goals);
    }

    /// <summary>What the Calendar page shows for these days.</summary>
    private async Task<IReadOnlyList<CalendarEntry>> AgendaAsync(AskRange? range, FinanceSnapshot? money, List<Goal> goals, CancellationToken ct)
    {
        var (from, to) = range is null ? (life.Today, life.Today) : (range.From, range.To);
        return CalendarViews.Build(await life.BlocksAsync(from, to, ct), await life.TasksAsync(0, ct), goals, money?.Bills ?? [],
            life.Zone, from, to, await reminders.OpenAsync(ct));
    }

    private async Task<AskData> DataAsync(AskRequest request, FinanceSnapshot? money, LibrarySnapshot lib, List<Habit> habits, List<Goal> goals, CancellationToken ct)
    {
        var data = new AskData(life.Today, reminders.NowLocal, life.Zone);
        // A comparison reads the span before the one asked about too.
        var from = request.Compare && request.Range is { } r ? r.Previous().From : request.Range?.From;
        return request.Tool switch
        {
            AskTool.Spending or AskTool.NetWorth or AskTool.Bills or AskTool.Accounts or AskTool.Income or AskTool.Subscriptions => data with { Finance = money },
            AskTool.TasksDue => data with { Tasks = await life.TasksAsync(0, ct) },
            AskTool.Sleep => data with
            {
                CheckIns = await life.RecentCheckInsAsync(Math.Clamp(life.Today.DayNumber - (from ?? life.Today.AddDays(-8)).DayNumber + 1, 1, 800), ct),
            },
            AskTool.Reminders => data with { Reminders = await reminders.OpenAsync(ct) },
            AskTool.Plays or AskTool.Collection => data with { Library = lib.Tiles },
            AskTool.Agenda => data with { Agenda = await AgendaAsync(request.Range, money, goals, ct) },
            AskTool.Habits => data with { Habits = habits },
            AskTool.Goals => data with { Goals = goals, Finance = money },
            AskTool.Wishlist => data with { Wishlist = lib.Wishlist },
            AskTool.Waiting or AskTool.People or AskTool.Wins or AskTool.Decisions or AskTool.Study => data with { Logs = logs is null ? LifeOsLogData.Empty : await logs.DataAsync(ct) },
            AskTool.Loans => data with { Loans = Core.MediaVault.Services.Loans.Out(lib.Releases, life.Today) },
            _ => data,
        };
    }
}
