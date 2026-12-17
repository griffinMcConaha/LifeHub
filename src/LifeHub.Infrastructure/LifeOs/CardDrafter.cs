using System.Net.Http.Json;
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
    public const int MaxCards = 5;
    public const int MaxSourceLength = 6000;

    public bool IsConfigured => options.Value.OllamaUri is not null;

    public async Task<CardDrafts> DraftAsync(string topic, string source, CancellationToken ct = default)
    {
        if (options.Value.OllamaUri is not { } root) return new([], "The local model isn't set up.");
        if (string.IsNullOrWhiteSpace(source)) return new([], "Add some notes to make cards from.");
        var text = source.Trim();
        if (text.Length > MaxSourceLength) text = text[..MaxSourceLength];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds * 3, 10, 300)));
        try
        {
            var body = new JsonObject
            {
                ["model"] = options.Value.Model,
                ["stream"] = false,
                // Same model as Ask and photos, so no thinking and the same keep-alive: a "15m" here
                // would let the shared model unload a quarter hour after drafting (decision 063).
                ["think"] = false,
                ["format"] = Schema(),
                ["options"] = new JsonObject { ["temperature"] = 0.2 },
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
                    new JsonObject { ["role"] = "user", ["content"] = $"Topic: {topic.Trim()}\n\nText:\n{text}" },
                },
            };
            if (OllamaRequest.KeepAlive(options.Value.KeepAlive) is { } keepAlive) body["keep_alive"] = keepAlive;
            using var payload = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.CreateClient(OllamaInterpreter.ClientName).PostAsync(new Uri(root, "/api/chat"), payload, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Study cards: the local model answered {Status}.", (int)response.StatusCode);
                return new([], "The local model didn't answer. Try again in a minute.");
            }
            var reply = await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token);
            var cards = Read(reply?["message"]?["content"]?.GetValue<string>());
            return cards.Count == 0 ? new([], "The model didn't come back with any usable cards.") : new(cards);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Study cards: the local model took too long.");
            return new([], "The model took too long. Try shorter notes.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or NotSupportedException)
        {
            logger.LogWarning("Study cards: the local model couldn't be used ({Error}).", ex.GetType().Name);
            return new([], "The local model couldn't be reached.");
        }
    }

    public const string SystemPrompt = """
        You write flash cards that help an engineer remember the text they give you.
        Write up to 5 cards. Each has a short question on the front and a short, exact answer on the back.
        Use only facts stated in the text. Never add facts, numbers or names that are not in it.
        Prefer questions about why and how over trivia. No yes/no questions. No numbering.
        """;

    /// <summary>Reads the model's JSON into cards: trimmed, capped, without empties or repeats, at most five.</summary>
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
                var front = Clean(item?["front"], 300);
                var back = Clean(item?["back"], 600);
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

    private static string? Clean(JsonNode? node, int max)
    {
        if (node is not JsonValue v || !v.TryGetValue<string>(out var s) || string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }

    private static JsonObject Schema()
    {
        static JsonObject Str() => new() { ["type"] = "string" };
        return new JsonObject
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
                        ["properties"] = new JsonObject { ["front"] = Str(), ["back"] = Str() },
                        ["required"] = new JsonArray("front", "back"),
                    },
                },
            },
            ["required"] = new JsonArray("cards"),
        };
    }
}
