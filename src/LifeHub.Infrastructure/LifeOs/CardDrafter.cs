using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights.Ask;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>Draft cards from the local model, or why there are none. Nothing is saved until you keep them.</summary>
public sealed record CardDrafts(IReadOnlyList<LessonCard> Cards, string? Problem = null);

/// <summary>
/// Asks the same local Ollama model Ask uses to draft study cards from a piece of text: today's
/// lesson or notes you paste. The model is told to use only what the text says, and the drafts are
/// shown for you to edit or drop, because a small model can still get facts wrong (decision 062).
/// The text is never logged.
/// </summary>
public sealed class CardDrafter(IHttpClientFactory http, IOptions<AskOptions> options, ILogger<CardDrafter> logger)
{
    public const int MaxCards = 6;
    public const int MaxSourceLength = 6000;

    public bool IsConfigured => options.Value.OllamaUri is not null;

    public async Task<CardDrafts> DraftAsync(string topic, string source, CancellationToken ct = default)
    {
        if (options.Value.OllamaUri is null) return new([], "The local model isn't set up.");
        if (string.IsNullOrWhiteSpace(source)) return new([], "Add some notes to make cards from.");
        var text = source.Trim();
        if (text.Length > MaxSourceLength) text = text[..MaxSourceLength];

        var (content, problem) = await StudyModel.AskAsync(http, options.Value, logger, "Study cards", SystemPrompt,
            $"Topic: {topic.Trim()}\n\nText:\n{text}", Schema(), "The model took too long. Try shorter notes.", ct);
        if (problem is not null) return new([], problem);
        var cards = Read(content);
        return cards.Count == 0 ? new([], "The model didn't come back with any usable cards.") : new(cards);
    }

    /// <summary>
    /// Asks for many small cards through different lenses (why, when, what breaks, compare), since
    /// a model left alone writes term-and-definition cards that test recognition, not understanding
    /// (decision 069).
    /// </summary>
    public const string SystemPrompt = """
        You write flash cards that help an engineer remember and use what the text they give you says.
        Write up to 6 cards. Each card asks one thing: a short question on the front and a short, exact answer on the back.
        Use only facts stated in the text. Never add facts, numbers or names that are not in it.
        Mix these kinds of question: why something works or is done that way; when to use it and when not to;
        what goes wrong if it's done wrong; how two things in the text differ; what a small example from the text gives.
        At most one card may ask what a term means. No yes/no questions. No numbering. Never put one fact on two cards.
        """;

    /// <summary>Reads the model's JSON into cards: trimmed, capped, without empties or repeats, at most six.</summary>
    public static IReadOnlyList<LessonCard> Read(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return [];
        try
        {
            if (JsonNode.Parse(content)?["cards"] is not JsonArray items) return [];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cards = new List<LessonCard>();
            foreach (var item in items)
            {
                var front = StudyModel.Clean(item?["front"], 300);
                var back = StudyModel.Clean(item?["back"], 600);
                if (front is null || back is null || !seen.Add(front)) continue;
                cards.Add(new LessonCard(front, back));
                if (cards.Count == MaxCards) break;
            }
            return cards;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private static JsonObject Schema() => new()
    {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["cards"] = new JsonObject
                {
                    ["type"] = "array",
                    ["maxItems"] = MaxCards,
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject { ["front"] = OllamaRequest.StringSchema(), ["back"] = OllamaRequest.StringSchema() },
                        ["required"] = new JsonArray("front", "back"),
                    },
                },
            },
        ["required"] = new JsonArray("cards"),
    };
}
