using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LifeHub.Infrastructure.Insights.Ask;

/// <summary>
/// What Ask and the photo reader send Ollama alike. They use one model (decision 063), so it can
/// stay loaded instead of the two pushing each other out of the one slot Ollama has.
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

    [GeneratedRegex(@"^-?(\d+(\.\d+)?(ns|us|µs|ms|s|m|h))+$")]
    private static partial Regex DurationRegex();
}
