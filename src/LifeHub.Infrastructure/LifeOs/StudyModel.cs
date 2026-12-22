using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Infrastructure.Insights.Ask;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>
/// One call to the local Ollama model for Study: drafting cards and checking an explanation. Same
/// model, no thinking and the same keep-alive as Ask and photos, so the one model stays loaded
/// (decision 063). What you wrote is never logged.
/// </summary>
internal static class StudyModel
{
    public const string NotAnswered = "The local model didn't answer. Try again in a minute.";
    public const string Unreachable = "The local model couldn't be reached.";

    /// <summary>The reply's JSON text, or why there's none.</summary>
    public static async Task<(string? Content, string? Problem)> AskAsync(
        IHttpClientFactory http, AskOptions options, ILogger logger, string feature,
        string system, string user, JsonObject schema, string tooSlow, CancellationToken ct)
    {
        if (options.OllamaUri is not { } root) return (null, "The local model isn't set up.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds * 3, 10, 300)));
        try
        {
            var body = OllamaRequest.Chat(options.Model, schema, new JsonObject { ["temperature"] = 0.2 }, system, OllamaRequest.UserMessage(user));
            using var response = await OllamaRequest.PostAsync(http.CreateClient(OllamaInterpreter.ClientName), root, "/api/chat", body, options.KeepAlive, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("{Feature}: the local model answered {Status}.", feature, (int)response.StatusCode);
                return (null, NotAnswered);
            }
            return (await OllamaRequest.AnswerAsync(response, timeout.Token), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("{Feature}: the local model took too long.", feature);
            return (null, tooSlow);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or NotSupportedException)
        {
            logger.LogWarning("{Feature}: the local model couldn't be used ({Error}).", feature, ex.GetType().Name);
            return (null, Unreachable);
        }
    }

    /// <summary>A JSON value as trimmed text no longer than max, or null when it's missing, blank or not text.</summary>
    public static string? Clean(JsonNode? node, int max)
    {
        if (node is not JsonValue v || !v.TryGetValue<string>(out var s) || string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }
}
