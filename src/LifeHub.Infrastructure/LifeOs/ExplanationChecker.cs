using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights.Ask;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>What the model made of your explanation, or why it couldn't say. You decide what to do with it.</summary>
public sealed record ExplanationFeedback(IReadOnlyList<string> Covered, IReadOnlyList<string> Missing, IReadOnlyList<string> Wrong, string? Problem = null)
{
    public static ExplanationFeedback Failed(string problem) => new([], [], [], problem);
}

/// <summary>
/// Compares the lesson in your own words with the lesson itself, using the local model: what you
/// covered, what you left out, and anything the lesson says differently (decision 069). A small
/// model can misjudge, so it only points things out; you still decide whether you've learned it.
/// </summary>
public sealed class ExplanationChecker(IHttpClientFactory http, IOptions<AskOptions> options, ILogger<ExplanationChecker> logger)
{
    public const int MaxPoints = 3;

    public bool IsConfigured => options.Value.OllamaUri is not null;

    public async Task<ExplanationFeedback> CheckAsync(SkillLesson lesson, string explanation, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lesson);
        if (options.Value.OllamaUri is null) return ExplanationFeedback.Failed("The local model isn't set up.");
        if (!Learning.Explained(explanation)) return ExplanationFeedback.Failed("Write a sentence or two first.");

        var (content, problem) = await StudyModel.AskAsync(http, options.Value, logger, "Explain it back", SystemPrompt,
            Prompt(lesson, explanation), Schema(), "The model took too long. Try again in a minute.", ct);
        if (problem is not null) return ExplanationFeedback.Failed(problem);
        var feedback = Read(content);
        return feedback.Covered.Count + feedback.Missing.Count + feedback.Wrong.Count == 0
            ? ExplanationFeedback.Failed("The model didn't come back with anything usable.")
            : feedback;
    }

    public const string SystemPrompt = """
        You check a learner's explanation of a lesson against the lesson. Answer in JSON.
        covered: up to 3 key points from the lesson that the learner got right, a few words each.
        missing: up to 3 key points from the lesson that the learner left out, one short sentence each, most important first.
        wrong: anything the learner said that the lesson contradicts, one short sentence each saying what the lesson says instead. Leave it empty when nothing is wrong.
        Judge only against the lesson. Never add facts that are not in it. Different wording is not wrong.
        """;

    /// <summary>The lesson, its cards as key points, and what you wrote.</summary>
    public static string Prompt(SkillLesson lesson, string explanation)
    {
        ArgumentNullException.ThrowIfNull(lesson);
        var sb = new StringBuilder();
        sb.Append("Lesson: ").AppendLine(lesson.Title).AppendLine().AppendLine(lesson.FullText).AppendLine().AppendLine("Key points:");
        foreach (var c in lesson.Cards) sb.Append("- ").Append(c.Front).Append(' ').AppendLine(c.Back);
        sb.AppendLine().AppendLine("Learner's explanation:").Append(explanation.Trim());
        return sb.ToString();
    }

    /// <summary>Reads the model's JSON: each list trimmed, without blanks or repeats, at most three.</summary>
    public static ExplanationFeedback Read(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return new([], [], []);
        try
        {
            var root = JsonNode.Parse(content);
            return new(List(root?["covered"]), List(root?["missing"]), List(root?["wrong"]));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return new([], [], []);
        }
    }

    private static IReadOnlyList<string> List(JsonNode? node)
    {
        if (node is not JsonArray items) return [];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var item in items)
        {
            if (StudyModel.Clean(item, 300) is not { } s || !seen.Add(s)) continue;
            list.Add(s);
            if (list.Count == MaxPoints) break;
        }
        return list;
    }

    private static JsonObject Schema()
    {
        static JsonObject Strings() => new() { ["type"] = "array", ["maxItems"] = MaxPoints, ["items"] = OllamaRequest.StringSchema() };
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["covered"] = Strings(), ["missing"] = Strings(), ["wrong"] = Strings() },
            ["required"] = new JsonArray("covered", "missing", "wrong"),
        };
    }
}
