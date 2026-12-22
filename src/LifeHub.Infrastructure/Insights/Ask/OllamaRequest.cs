using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LifeHub.Infrastructure.Insights.Ask;

/// <summary>
/// What Ask, Study and the photo reader send Ollama alike. They use one model (decision 063), so it
/// can stay loaded instead of pushing another out of the one slot Ollama has.
/// </summary>
public static partial class OllamaRequest
{
    /// <summary>
    /// Reads images, follows a JSON schema and picks tools well, in about 3.4 GB: one model for
    /// both features fits under the 6 GB cap with room to spare.
    /// </summary>
    public const string DefaultModel = "qwen3.5:4b";

    /// <summary>How long Ollama keeps the model after a request. "-1" = until it's stopped.</summary>
    public const string DefaultKeepAlive = "-1";

    /// <summary>
    /// "-1" and other whole numbers go as seconds (negative = keep loaded); "10m" or "24h" go as
    /// written; empty leaves it to the server's OLLAMA_KEEP_ALIVE. Anything else would make Ollama
    /// refuse every request, so it falls back to keeping the model loaded.
    /// </summary>
    public static JsonNode? KeepAlive(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (int.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var seconds)) return seconds;
        return DurationRegex().IsMatch(v) ? v : (JsonNode)(-1);
    }

    /// <summary>A server address from the settings; null when it's empty or isn't http(s), which turns the feature off.</summary>
    public static Uri? ServerUri(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) ? u : null;

    /// <summary>
    /// A chat request whose answer has to be JSON that fits <paramref name="schema"/>. Thinking models
    /// (Qwen3.5) think first unless told not to, which costs hundreds of tokens and can use up the
    /// reply's cap before any JSON; models that can't think accept false.
    /// </summary>
    internal static JsonObject Chat(string model, JsonObject schema, JsonObject options, string system, JsonObject user) => new()
    {
        ["model"] = model,
        ["stream"] = false,
        ["think"] = false,
        ["format"] = schema,
        ["options"] = options,
        ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system }, user),
    };

    internal static JsonObject UserMessage(string content) => new() { ["role"] = "user", ["content"] = content };

    /// <summary>A JSON schema for a plain string.</summary>
    internal static JsonObject StringSchema() => new() { ["type"] = "string" };

    /// <summary>Posts a request with the keep-alive the settings ask for.</summary>
    internal static async Task<HttpResponseMessage> PostAsync(HttpClient client, Uri root, string path, JsonObject body, string? keepAlive, CancellationToken ct)
    {
        if (KeepAlive(keepAlive) is { } value) body["keep_alive"] = value;
        // A sized body rather than a chunked stream, which some proxies in front of Ollama refuse.
        using var payload = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri(root, path), payload, ct);
    }

    /// <summary>The text of a chat answer, or null when it holds none.</summary>
    internal static async Task<string?> AnswerAsync(HttpResponseMessage response, CancellationToken ct) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>(ct))?["message"]?["content"]?.GetValue<string>();

    /// <summary>Checks the server answers and the configured model has been pulled.</summary>
    internal static async Task<ModelStatus> StatusAsync(HttpClient client, Uri? root, string model, CancellationToken ct)
    {
        if (root is null) return new(ModelState.Off, model, []);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var response = await client.GetAsync(new Uri(root, "/api/tags"), timeout.Token);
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

    [GeneratedRegex(@"^-?(\d+(\.\d+)?(ns|us|µs|ms|s|m|h))+$")]
    private static partial Regex DurationRegex();
}
