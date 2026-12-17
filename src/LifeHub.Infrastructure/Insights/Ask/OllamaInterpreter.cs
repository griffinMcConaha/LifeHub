using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Core.Insights.Ask;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights.Ask;

/// <summary>Bound from the "Ask" section. Empty <see cref="OllamaUrl"/> = built-in rules only.</summary>
public sealed class AskOptions
{
    public const string SectionName = "Ask";

    /// <summary>Your own Ollama server, e.g. http://ollama:11434 from the optional compose service.</summary>
    public string? OllamaUrl { get; set; }

    /// <summary>
    /// A small model that follows instructions well; it only picks a query, it never writes numbers.
    /// The same model as the photo reader's by default, so the one model stays loaded (decision 063).
    /// </summary>
    public string Model { get; set; } = OllamaRequest.DefaultModel;

    /// <summary>How long to wait for the model before answering with the built-in rules instead.</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>How long Ollama keeps the model after a question; "-1" keeps it loaded (see <see cref="OllamaRequest.KeepAlive"/>).</summary>
    public string? KeepAlive { get; set; } = OllamaRequest.DefaultKeepAlive;

    public Uri? OllamaUri =>
        Uri.TryCreate(OllamaUrl?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) ? u : null;
}

public enum ModelState { Off, Unreachable, ModelMissing, Ready }

/// <summary>Whether the local model can be used, and what's wrong if not. Never holds a question.</summary>
public sealed record ModelStatus(ModelState State, string Model, IReadOnlyList<string> Available, string? Problem = null);

/// <summary>
/// Asks a local Ollama model which one of Ask's queries a question means, as JSON that has to fit a
/// schema. The model sees the question, today's date and the budget category names; it answers with
/// a query, and LifeHub's own code runs it. Anything unreadable comes back as null and the rules take over.
/// </summary>
public sealed class OllamaInterpreter(IHttpClientFactory http, IOptions<AskOptions> options, ILogger<OllamaInterpreter> logger)
{
    public const string ClientName = "ollama";
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    /// <summary>The most a reply may run to. Every field filled in, a long draft title included, is about 90.</summary>
    public const int MaxReplyTokens = 128;

    public bool IsConfigured => options.Value.OllamaUri is not null;
    public string Model => options.Value.Model;

    private static readonly string[] Tools = ["help", "spending", "net_worth", "bills", "tasks_due", "sleep", "reminders", "plays", "habits", "goals", "wishlist", "waiting", "people", "wins", "decisions", "study", "loans", "collection", "accounts", "income", "subscriptions", "calendar", "draft_task", "draft_reminder"];
    private static readonly string[] Facts = ["count", "value", "most_valuable", "newest", "not_played", "needs_grading"];
    private static readonly string[] Kinds = ["all", "records", "CDs", "cassettes", "albums", "games", "books", "movies"];
    private static readonly string[] Periods = ["none", "today", "yesterday", "tomorrow", "this_week", "last_week", "next_week", "this_month", "last_month", "this_year", "last_year", "last_7_days", "last_30_days", "next_7_days", "next_30_days", "month"];

    /// <summary>Checks the server answers and the configured model has been pulled.</summary>
    public async Task<ModelStatus> StatusAsync(CancellationToken ct)
    {
        var model = options.Value.Model;
        if (options.Value.OllamaUri is not { } root) return new(ModelState.Off, model, []);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var response = await http.CreateClient(ClientName).GetAsync(new Uri(root, "/api/tags"), timeout.Token);
            if (!response.IsSuccessStatusCode) return new(ModelState.Unreachable, model, [], $"The server answered {(int)response.StatusCode}.");
            var tags = await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token);
            var names = (tags?["models"] as JsonArray ?? [])
                .Select(m => m?["name"]?.GetValue<string>()).OfType<string>().Order(StringComparer.Ordinal).ToList();
            var wanted = model.Contains(':', StringComparison.Ordinal) ? model : model + ":latest";
            return names.Contains(wanted, StringComparer.OrdinalIgnoreCase) || names.Contains(model, StringComparer.OrdinalIgnoreCase)
                ? new(ModelState.Ready, model, names)
                : new(ModelState.ModelMissing, model, names);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(ModelState.Unreachable, model, [], "No answer within 10 seconds.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or NotSupportedException)
        {
            return new(ModelState.Unreachable, model, [], ex is HttpRequestException ? "The address didn't answer." : "The answer wasn't Ollama's.");
        }
    }

    public async Task<AskRequest?> InterpretAsync(string question, AskContext context, CancellationToken ct)
    {
        if (options.Value.OllamaUri is not { } root) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 3, 300)));
        try
        {
            var body = new JsonObject
            {
                ["model"] = options.Value.Model,
                ["stream"] = false,
                // Thinking models (Qwen3.5) think first unless told not to, which costs hundreds of
                // tokens; models that can't think accept false.
                ["think"] = false,
                ["format"] = Schema(),
                ["options"] = new JsonObject
                {
                    ["temperature"] = 0,
                    // A reply is "tool" plus the few fields that apply, 15 to 40 tokens. The cap
                    // ends a looping model in seconds; cut-off JSON fails to read and the rules answer.
                    ["num_predict"] = MaxReplyTokens,
                },
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = SystemPrompt(context) },
                    new JsonObject { ["role"] = "user", ["content"] = question },
                },
            };
            if (OllamaRequest.KeepAlive(options.Value.KeepAlive) is { } keepAlive) body["keep_alive"] = keepAlive;
            // A sized body rather than a chunked stream, which some proxies in front of Ollama refuse.
            using var payload = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.CreateClient(ClientName).PostAsync(new Uri(root, "/api/chat"), payload, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Ask: the local model answered {Status}; using the built-in rules.", (int)response.StatusCode);
                return null;
            }
            var reply = await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token);
            var content = reply?["message"]?["content"]?.GetValue<string>();
            return content is null ? null : Read(content, context);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Ask: the local model took longer than {Seconds}s; using the built-in rules.", options.Value.TimeoutSeconds);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or NotSupportedException)
        {
            // The question itself is never logged.
            logger.LogWarning("Ask: the local model couldn't be used ({Error}); using the built-in rules.", ex.GetType().Name);
            return null;
        }
    }

    public static string SystemPrompt(AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var categories = context.Categories.Count == 0 ? "(none)" : string.Join(", ", context.Categories.Take(80));
        var habits = context.HabitNames.Count == 0 ? "(none)" : string.Join(", ", context.HabitNames.Take(40));
        var goals = context.GoalNames.Count == 0 ? "(none)" : string.Join(", ", context.GoalNames.Take(40));
        return $"""
            You route one question about the user's own personal data to exactly one query. You never answer the question yourself.
            Today is {context.Today.ToString("dddd, yyyy-MM-dd", Us)}.

            Queries:
            - spending: money spent, optionally in one budget category, over a period.
            - net_worth: net worth, assets and debts.
            - bills: unpaid bills coming due.
            - tasks_due: tasks due or planned (to-dos, what's on today).
            - sleep: how the user slept.
            - reminders: reminders coming up.
            - plays: records/music played, optionally by one artist.
            - habits: how the user is keeping up habits, optionally one habit (put its name in "name").
            - goals: progress on goals, optionally one goal (put its name in "name").
            - wishlist: records the user wants to buy; "under" is a price limit in dollars if one is given.
            - waiting: things the user is waiting on from other people.
            - people: who the user should reach out to or keep in touch with.
            - wins: work wins or accomplishments the user logged, over a period.
            - decisions: decisions the user logged and ones ready to look back on.
            - study: flash cards due to study.
            - loans: records the user lent out and who has them.
            - collection: what the user OWNS, not what they played. "fact" is count, value (what it's worth), most_valuable, newest (added or bought lately), not_played or needs_grading; "kind" is the sort of item.
            - accounts: how much is in a bank account, cash on hand, or owed on a card or loan.
            - income: money the user earned or was paid, over a period.
            - subscriptions: subscriptions and other repeating charges.
            - calendar: what is on the user's calendar or schedule, whether they are free, over a period.
            - draft_task: the user asks to add a task. Put the task in "title" without the date words; put any date in "date".
            - draft_reminder: the user asks to be reminded. Put what to remember in "title" without date or time words; "date" and "time" if given.
            - help: anything else.

            Examples:
            "how big is my vinyl stash" -> tool collection, fact count, kind records
            "what's left in the bank" -> tool accounts
            "how much did work pay me last month" -> tool income, period last_month
            "is tomorrow busy" -> tool calendar, period tomorrow
            "what did I blow on takeout last week" -> tool spending, period last_week, category = the closest budget category
            "tell me a joke" -> tool help

            Budget categories (use one exactly as written, or ""): {categories}
            Habits: {habits}
            Goals: {goals}
            "compare" is true when the question compares the period asked about with the one before it (more than, vs, compared to).
            "period" is the time span asked about; use "month" with "month" = "YYYY-MM" for a named month, "none" when no span is given.
            "date" is YYYY-MM-DD and "time" is HH:MM (24-hour).
            Write "tool" and only the fields that apply to this question; leave every other field out.
            """;
    }

    private static JsonObject Schema()
    {
        static JsonObject Str() => new() { ["type"] = "string" };
        static JsonObject Enum(string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. values.Select(v => (JsonNode)v)]) };
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["tool"] = Enum(Tools),
                ["period"] = Enum(Periods),
                ["month"] = Str(),
                ["category"] = Str(),
                ["artist"] = Str(),
                ["title"] = Str(),
                ["date"] = Str(),
                ["time"] = Str(),
                ["name"] = Str(),
                ["compare"] = new JsonObject { ["type"] = "boolean" },
                ["under"] = new JsonObject { ["type"] = "number" },
                ["fact"] = Enum(Facts),
                ["kind"] = Enum(Kinds),
            },
            // Only the query is required, so the model writes the few fields a question needs rather
            // than ten mostly empty ones: on two CPU cores every token out costs time (decision 063).
            ["required"] = new JsonArray("tool"),
        };
    }

    /// <summary>Checks the model's JSON and turns it into a request; null when it doesn't hold together.</summary>
    public static AskRequest? Read(string json, AskContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
        if (o is null) return null;
        string S(string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";

        var tool = S("tool") switch
        {
            "spending" => AskTool.Spending, "net_worth" => AskTool.NetWorth, "bills" => AskTool.Bills,
            "tasks_due" => AskTool.TasksDue, "sleep" => AskTool.Sleep, "reminders" => AskTool.Reminders,
            "plays" => AskTool.Plays, "habits" => AskTool.Habits, "goals" => AskTool.Goals, "wishlist" => AskTool.Wishlist,
            "waiting" => AskTool.Waiting, "people" => AskTool.People, "wins" => AskTool.Wins, "decisions" => AskTool.Decisions, "study" => AskTool.Study, "loans" => AskTool.Loans,
            "collection" => AskTool.Collection, "accounts" => AskTool.Accounts, "income" => AskTool.Income, "subscriptions" => AskTool.Subscriptions, "calendar" => AskTool.Agenda,
            "draft_task" => AskTool.DraftTask, "draft_reminder" => AskTool.DraftReminder,
            "help" => AskTool.Help, _ => (AskTool?)null,
        };
        if (tool is null) return null;

        var category = S("category") is { Length: > 0 } c
            ? context.Categories.FirstOrDefault(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase)) ?? AskRules.MatchCategory(c, context.Categories)
            : null;
        var artist = S("artist") is { Length: > 1 } a ? AskRules.MatchArtist(a, context.Artists) ?? a : null;
        var title = S("title") is { Length: > 0 } t ? t[..Math.Min(t.Length, 300)] : null;
        DateOnly? date = DateOnly.TryParseExact(S("date"), "yyyy-MM-dd", Us, DateTimeStyles.None, out var d) && Math.Abs(d.DayNumber - context.Today.DayNumber) <= 3660 ? d : null;
        TimeOnly? time = TimeOnly.TryParseExact(S("time"), ["HH:mm", "H:mm"], Us, DateTimeStyles.None, out var tm) ? tm : null;

        // A name only counts if it is one of the owner's own habits or goals.
        var name = S("name") is { Length: > 1 } n
            ? tool == AskTool.Habits ? AskRules.MatchName(n, context.HabitNames) : tool == AskTool.Goals ? AskRules.MatchName(n, context.GoalNames) : null
            : null;
        var compare = o["compare"] is JsonValue cv && cv.TryGetValue<bool>(out var cb) && cb;
        decimal? under = o["under"] is JsonValue uv && uv.TryGetValue<decimal>(out var ud) && ud is > 0 and < 100_000 ? ud : null;

        if (tool is AskTool.DraftTask or AskTool.DraftReminder && string.IsNullOrWhiteSpace(title)) return null;
        if (tool == AskTool.DraftReminder) date ??= context.Today;
        var period = Period(S("period"), S("month"), context.Today);
        if (tool == AskTool.Habits) period ??= new AskRange(context.Today.AddDays(-6), context.Today, "the last 7 days");
        if (compare && tool is AskTool.Spending or AskTool.Plays) period ??= AskDates.MonthOf(context.Today, context.Today);
        if (compare && tool == AskTool.Sleep) period ??= new AskRange(context.Today.AddDays(-7), context.Today.AddDays(-1), "the last 7 nights");
        if (tool == AskTool.Collection)
        {
            var fact = S("fact") switch
            {
                "value" => AskCollectionFact.Value, "most_valuable" => AskCollectionFact.MostValuable, "newest" => AskCollectionFact.Newest,
                "not_played" => AskCollectionFact.NotPlayed, "needs_grading" => AskCollectionFact.NeedsGrading, _ => AskCollectionFact.Count,
            };
            // An artist the model names must be one in the library: a made-up one would turn "how many" into "none".
            return new AskRequest(AskTool.Collection, fact is AskCollectionFact.Newest or AskCollectionFact.NotPlayed ? period : null,
                Artist: S("artist") is { Length: > 1 } by ? AskRules.MatchArtist(by, context.Artists) : null,
                Kind: S("kind") is { Length: > 0 } k and not "all" ? AskLookups.KindOf(k) : null, Fact: fact);
        }
        if (tool is AskTool.Accounts or AskTool.Subscriptions) return new AskRequest(tool.Value);
        if (tool == AskTool.Income) return new AskRequest(AskTool.Income, period ?? AskDates.MonthOf(context.Today, context.Today));
        if (tool == AskTool.Agenda) return new AskRequest(AskTool.Agenda, period ?? new AskRange(context.Today, context.Today, "today"));
        return new AskRequest(tool.Value, period, category, artist, title, date, time,
            Name: name, Compare: compare && tool is AskTool.Spending or AskTool.Sleep or AskTool.Plays, Under: tool == AskTool.Wishlist ? under : null);
    }

    private static AskRange? Period(string period, string month, DateOnly today)
    {
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var first = new DateOnly(today.Year, today.Month, 1);
        return period switch
        {
            "today" => new(today, today, "today"),
            "yesterday" => new(today.AddDays(-1), today.AddDays(-1), "yesterday"),
            "tomorrow" => new(today.AddDays(1), today.AddDays(1), "tomorrow"),
            "this_week" => new(week, week.AddDays(6), "this week"),
            "last_week" => new(week.AddDays(-7), week.AddDays(-1), "last week"),
            "next_week" => new(week.AddDays(7), week.AddDays(13), "next week"),
            "this_month" => AskDates.MonthOf(today, today),
            "last_month" => AskDates.MonthOf(first.AddMonths(-1), today),
            "this_year" => new(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31), "this year"),
            "last_year" => new(new DateOnly(today.Year - 1, 1, 1), new DateOnly(today.Year - 1, 12, 31), "last year"),
            "last_7_days" => new(today.AddDays(-6), today, "the last 7 days"),
            "last_30_days" => new(today.AddDays(-29), today, "the last 30 days"),
            "next_7_days" => new(today, today.AddDays(6), "the next 7 days"),
            "next_30_days" => new(today, today.AddDays(29), "the next 30 days"),
            "month" when DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", Us, DateTimeStyles.None, out var m)
                && Math.Abs(m.Year - today.Year) <= 10 => AskDates.MonthOf(m, today),
            _ => null,
        };
    }
}
