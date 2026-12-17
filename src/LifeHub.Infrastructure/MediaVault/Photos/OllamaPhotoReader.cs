using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Insights.Ask;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.Photos;

/// <summary>Bound from the "Photos" section. Empty <see cref="OllamaUrl"/> = barcodes read on the device only.</summary>
public sealed class PhotoReaderOptions
{
    public const string SectionName = "Photos";

    /// <summary>Your own Ollama server, e.g. http://ollama:11434 from the optional compose service (the same one Ask uses).</summary>
    public string? OllamaUrl { get; set; }

    /// <summary>
    /// A small vision model that reads printed text well. The same model as Ask's by default, so the
    /// one model stays loaded (decision 063); qwen3-vl:2b-instruct was the photo-only model before.
    /// </summary>
    public string Model { get; set; } = OllamaRequest.DefaultModel;

    /// <summary>How long to wait for one photo before falling back to the barcode or Match later.</summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Background reading of Match later photos waits this much longer, since nobody is watching.</summary>
    public int BackgroundTimeoutSeconds { get; set; } = 600;

    /// <summary>How long Ollama keeps the model after a reading; "-1" keeps it loaded (see <see cref="OllamaRequest.KeepAlive"/>).</summary>
    public string? KeepAlive { get; set; } = OllamaRequest.DefaultKeepAlive;

    public Uri? OllamaUri =>
        Uri.TryCreate(OllamaUrl?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) ? u : null;
}

/// <summary>
/// Reads a record photo with a local vision model through Ollama. The model sees the photo and a
/// fixed instruction, and must answer as JSON that fits a schema: it only reads text off the
/// photo, and LifeHub does the searching (as with Ask, decision 028). Anything that doesn't fit,
/// or a timeout, comes back as null so the caller falls back. Nothing read is ever logged.
/// </summary>
public sealed partial class OllamaPhotoReader(IHttpClientFactory http, IOptions<PhotoReaderOptions> options, ILogger<OllamaPhotoReader> logger) : IRecordPhotoReader
{
    public const string ClientName = "ollama-photos";

    /// <summary>
    /// The longest side to send the model. Measured with qwen3-vl:2b on a CPU: a back sleeve took
    /// 51 s at 1600 px and 31 s at 1024 px with the same reading; a runout took 84 s at 1600 px with
    /// three misread characters and 27 s at 1024 px read exactly. Below 1024 px the model scales the
    /// image back up, so smaller saves nothing. The photo kept with a copy stays larger.
    /// </summary>
    public const int BestPhotoSide = 1024;

    public PhotoReaderState State => options.Value.OllamaUri is null ? PhotoReaderState.Off : PhotoReaderState.Ready;
    public string Name => options.Value.Model;

    /// <summary>
    /// A generate request with no prompt makes Ollama load the model and keep it as long as a
    /// reading would; a model already loaded just has its time renewed.
    /// </summary>
    public async Task WarmUpAsync(CancellationToken cancellationToken)
    {
        if (options.Value.OllamaUri is not { } root) return;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 5, 900)));
            var body = new JsonObject { ["model"] = options.Value.Model };
            if (OllamaRequest.KeepAlive(options.Value.KeepAlive) is { } keepAlive) body["keep_alive"] = keepAlive;
            using var payload = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.CreateClient(ClientName).PostAsync(new Uri(root, "/api/generate"), payload, cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            // Best effort: the reading itself will load the model, or report the problem.
        }
    }

    public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) =>
        ReadAsync(photo, hint, TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 5, 900)), cancellationToken);

    public async Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        if (options.Value.OllamaUri is not { } root) return null;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            var body = new JsonObject
            {
                ["model"] = options.Value.Model,
                ["stream"] = false,
                // Qwen3.5 thinks first unless told not to, which would use up num_predict below
                // before any JSON; models that can't think accept false.
                ["think"] = false,
                ["format"] = hint == PhotoSubject.Runout ? RunoutSchema() : Schema(),
                ["options"] = new JsonObject
                {
                    ["temperature"] = 0,
                    ["num_ctx"] = 4096,
                    // A small model can loop ("MASTERED BY CAPITOL TITLES" 2,800 tokens long, five
                    // minutes). Real answers are ~35 tokens for a runout and ~110 for a sleeve, so a
                    // cap ends a loop in seconds; the cut-off JSON then fails to parse and the
                    // caller falls back as for any failed reading.
                    ["num_predict"] = hint == PhotoSubject.Runout ? 96 : 256,
                },
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = hint == PhotoSubject.Runout ? RunoutPrompt : SystemPrompt },
                    new JsonObject
                    {
                        ["role"] = "user",
                        ["content"] = UserPrompt(hint),
                        ["images"] = new JsonArray(Convert.ToBase64String(photo.Bytes)),
                    },
                },
            };
            if (OllamaRequest.KeepAlive(options.Value.KeepAlive) is { } keepAlive) body["keep_alive"] = keepAlive;
            using var payload = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.CreateClient(ClientName).PostAsync(new Uri(root, "/api/chat"), payload, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                LogStatus(logger, (int)response.StatusCode);
                return null;
            }
            var reply = await response.Content.ReadFromJsonAsync<JsonObject>(cts.Token);
            var content = reply?["message"]?["content"]?.GetValue<string>();
            return content is null ? null : Read(content, options.Value.Model);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimeout(logger, (int)timeout.TotalSeconds);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or NotSupportedException)
        {
            LogFailed(logger, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Checks the server answers and the model has been pulled, for Settings.</summary>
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

    // The answer is the slow part on a CPU (about 14 tokens a second), so the request asks for as
    // little JSON as it can. Measured on a back sleeve and a runout: a confidence object per field
    // took 53 s and 52 s (150–210 tokens out); plain fields and one "unsure" list, 43 s and 40 s;
    // the runout-only request 33 s. The old prompt's example format words ("180 gram", "CD") were
    // also copied into answers for photos that showed none of them, so there are none now.

    /// <summary>For sleeves and labels: plain fields, plus the names of any that were hard to read.</summary>
    public const string SystemPrompt = """
        You read printed and etched text off one photo of a music record: its sleeve, its label or the run-out area of the disc.
        Copy text exactly as printed. Never guess or correct anything from what you know about music: leave a field "" if you can't read it.
        subject: front_cover (the picture side of the sleeve), back_sleeve (the side with the track list), label (the round paper label on the disc), runout (the shiny ring around that label) or other. artist, title. label: the record company. catalog_number: the label's code for this release. barcode: the digits under a barcode. format: format words printed on it. runout: only for a run-out photo, everything etched or stamped between the last groove and the label, marks and mastering names included.
        unsure: the names of fields where some characters were hard to make out.
        """;

    /// <summary>For the runout step: only the etching, which is all that step uses.</summary>
    public const string RunoutPrompt = """
        You read the run-out area of a record from one photo: the text etched or stamped between the last groove and the label.
        Copy every mark exactly, including mastering names and symbols. Never guess or correct anything. Leave "" if nothing is legible.
        unsure: true if some characters were hard to make out.
        """;

    private static string UserPrompt(PhotoSubject hint) => hint switch
    {
        PhotoSubject.Runout => "Read the run-out text.",
        PhotoSubject.Label => "This is the label of a record. Read what is printed on it.",
        PhotoSubject.BackSleeve => "This is the back of a record sleeve. Read what is printed on it.",
        PhotoSubject.FrontCover => "This is the front cover of a record. Read what is printed on it.",
        _ => "Read what is printed on this record.",
    };

    private static readonly string[] Subjects = ["front_cover", "back_sleeve", "label", "runout", "other"];
    private static readonly string[] Fields = ["artist", "title", "label", "catalog_number", "barcode", "runout"];

    private static JsonObject Str() => new() { ["type"] = "string" };
    private static JsonObject Enum(string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. values.Select(v => (JsonNode)v)]) };

    private static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["subject"] = Enum(Subjects),
            ["artist"] = Str(),
            ["title"] = Str(),
            ["label"] = Str(),
            ["catalog_number"] = Str(),
            ["barcode"] = Str(),
            ["format"] = new JsonObject { ["type"] = "array", ["items"] = Str() },
            ["runout"] = Str(),
            ["unsure"] = new JsonObject { ["type"] = "array", ["items"] = Enum(Fields) },
        },
        ["required"] = new JsonArray("subject", "artist", "title", "label", "catalog_number", "barcode", "format", "runout", "unsure"),
    };

    private static JsonObject RunoutSchema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject { ["runout"] = Str(), ["unsure"] = new JsonObject { ["type"] = "boolean" } },
        ["required"] = new JsonArray("runout", "unsure"),
    };

    /// <summary>
    /// Checks the model's JSON and turns it into a reading; null when it isn't the shape asked for.
    /// Reads today's plain fields with an "unsure" list (or, for a runout photo, "unsure": true), and
    /// the earlier shape with a {text, confidence} per field and runouts by side.
    /// </summary>
    public static PhotoReading? Read(string json, string readBy)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
        if (o is null) return null;

        static string Text(JsonNode? node, int max)
        {
            var s = node is JsonValue v && v.TryGetValue<string>(out var t) ? t : "";
            s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return s.Length > max ? "" : s; // Overlong text is a model rambling, not a label.
        }
        static double Confidence(JsonNode? node) => Text(node, 10) switch
        {
            "high" => ReadValue.High,
            "medium" => ReadValue.Medium,
            _ => ReadValue.Low,
        };

        // A field the model called hard to read is still searched with, but counts for less and is flagged.
        var unsureAll = o["unsure"] is JsonValue u && u.TryGetValue<bool>(out var b) && b;
        var unsure = (o["unsure"] as JsonArray ?? []).Select(n => Text(n, 20)).ToHashSet(StringComparer.Ordinal);
        // A small model sometimes names every field, empty ones included: then the list says nothing.
        if (unsure.Any(f => o[f] is JsonValue && Text(o[f], 200).Length == 0)) unsure.Clear();
        double Sureness(string field) => unsureAll || unsure.Contains(field) ? ReadValue.Medium : ReadValue.High;

        ReadValue? Value(string field, int max) => o[field] switch
        {
            JsonObject f when Text(f["text"], max) is { Length: > 0 } t && !Placeholder(t) => new ReadValue(t, Confidence(f["confidence"])),
            JsonValue when Text(o[field], max) is { Length: > 0 } t && !Placeholder(t) => new ReadValue(t, Sureness(field)),
            _ => null,
        };

        var barcode = Value("barcode", 40);
        var cleanBarcode = Barcodes.Clean(barcode?.Text);

        var runouts = new List<RunoutSideReading>();
        // One photo of the dead wax is one side; which side is the owner's to say.
        if (o["runout"] is JsonValue && Text(o["runout"], 120) is { Length: > 0 } etched && !Placeholder(etched))
        {
            runouts.Add(new RunoutSideReading("A", etched, Sureness("runout")));
        }
        foreach (var item in (o["runout"] as JsonArray ?? []).OfType<JsonObject>().Take(8))
        {
            var side = Side(Text(item["side"], 10));
            var text = Text(item["text"], 80);
            if (side is null || text.Length == 0 || Placeholder(text) || runouts.Any(r => r.Side == side)) continue;
            // Each side's etching differs (at least in its side number), so the same text twice
            // is the model copying one side it saw into another: keep the first.
            if (runouts.Any(r => RunoutMatcher.Normalize(r.Text) == RunoutMatcher.Normalize(text))) continue;
            runouts.Add(new RunoutSideReading(side, text, Confidence(item["confidence"])));
        }

        return new PhotoReading
        {
            Subject = Text(o["subject"], 20) switch
            {
                "front_cover" => PhotoSubject.FrontCover,
                "back_sleeve" => PhotoSubject.BackSleeve,
                "label" => PhotoSubject.Label,
                "runout" => PhotoSubject.Runout,
                // The runout-only answer has no subject: it can only be a runout.
                "" when o["subject"] is null && o["artist"] is null && runouts.Count > 0 => PhotoSubject.Runout,
                _ => PhotoSubject.Unknown,
            },
            Artist = Value("artist", 200),
            Title = Value("title", 200),
            Label = Value("label", 120),
            CatalogNumber = Value("catalog_number", 40),
            Barcode = cleanBarcode is null ? null : barcode! with { Text = cleanBarcode },
            FormatHints = (o["format"] as JsonArray ?? []).Select(f => Text(f, 40)).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList(),
            Runouts = runouts.OrderBy(r => r.Side, StringComparer.Ordinal).ToList(),
            ReadBy = readBy,
        };
    }

    /// <summary>"A", "side b", "Side 2" → "A", "B", "B"; anything past H or unreadable → null.</summary>
    private static string? Side(string text)
    {
        var m = SideRegex().Match(text);
        if (!m.Success) return null;
        var v = m.Groups[1].Value.ToUpperInvariant();
        if (v.Length == 1 && v[0] is >= 'A' and <= 'H') return v;
        return int.TryParse(v, out var n) && n is >= 1 and <= 8 ? ((char)('A' + n - 1)).ToString() : null;
    }

    /// <summary>What small models write instead of leaving a field empty.</summary>
    private static bool Placeholder(string text) =>
        text.Trim('.', ' ', '-', '?').Length == 0
        || text.Equals("unknown", StringComparison.OrdinalIgnoreCase)
        || text.Equals("n/a", StringComparison.OrdinalIgnoreCase)
        || text.Equals("none", StringComparison.OrdinalIgnoreCase)
        || text.Equals("not visible", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?:side\s*)?([A-Ha-h]|[1-8])$", RegexOptions.IgnoreCase)]
    private static partial Regex SideRegex();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Photo reader: the local model answered {Status}; falling back.")]
    private static partial void LogStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Photo reader: no answer within {Seconds}s; falling back.")]
    private static partial void LogTimeout(ILogger logger, int seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Photo reader: the local model couldn't be used ({Error}); falling back.")]
    private static partial void LogFailed(ILogger logger, string error);
}
