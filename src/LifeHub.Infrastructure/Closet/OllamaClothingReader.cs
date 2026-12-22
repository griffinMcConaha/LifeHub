using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Core.Closet;
using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.MediaVault.Photos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Closet;

/// <summary>
/// Reads clothing photos with the same local model, server and settings as record photos (the "Photos" section), so
/// nothing new is set up and the photos stay on the owner's server. The model picks from fixed lists: left to its own
/// words, "charcoal", "dark grey" and "slate" would be three colors. It's never asked for a size or fabric from a photo
/// of the piece, because neither can be seen; both come off the tag, copied as printed. Nothing read is logged.
/// </summary>
public sealed partial class OllamaClothingReader(IHttpClientFactory http, IOptions<PhotoReaderOptions> options, ILogger<OllamaClothingReader> logger) : IClothingReader
{
    public PhotoReaderState State => options.Value.OllamaUri is null ? PhotoReaderState.Off : PhotoReaderState.Ready;
    public string Name => options.Value.Model;

    public const string PiecePrompt = """
        You sort a wardrobe. Look at the one main piece of clothing, pair of shoes or accessory in the photo and pick what fits best. Ignore hangers, furniture, other clothes and anyone wearing it.
        kind: what it is. shirt means it has a collar and buttons all the way down, flannels included. long_sleeve is a T-shirt with long sleeves. hoodie includes sweatshirts. If nothing fits, other.
        color: the color most of it is. second_color: another color that covers a good part of it, or none. pattern: solid when it has none.
        brand: only a brand name or logo text you can read on the piece, copied as printed. Otherwise "".
        unsure: the names of fields you had to guess, for example when the light makes navy and black look alike.
        """;

    public const string TagPrompt = """
        You read the tag of a piece of clothing or a shoe from one photo. Copy text exactly as printed. Never guess: leave a field "" if you can't read it or it isn't there.
        brand: the maker's name. size: only the size, such as a letter size, a waist and length or a shoe size. If several countries are listed, the US one. Not a style number, price or washing temperature. material: the fabric line with its percentages.
        unsure: the names of fields where some characters were hard to make out.
        """;

    public async Task<ClothingReading?> ReadAsync(StoredImage photo, ClothingPhoto shows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        if (options.Value.OllamaUri is not { } root) return null;
        // Always in the background, so it gets the long wait.
        var timeout = TimeSpan.FromSeconds(Math.Clamp(options.Value.BackgroundTimeoutSeconds, 5, 900));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            var piece = shows == ClothingPhoto.Piece;
            // An answer is 50 to 80 tokens; the cap ends a small model's loop in seconds.
            var modelOptions = new JsonObject { ["temperature"] = 0, ["num_ctx"] = 4096, ["num_predict"] = 160 };
            var message = OllamaRequest.UserMessage(piece ? "What is this piece?" : "Read this tag.");
            message["images"] = new JsonArray(Convert.ToBase64String(photo.Bytes));
            var body = OllamaRequest.Chat(options.Value.Model, piece ? PieceSchema() : TagSchema(), modelOptions, piece ? PiecePrompt : TagPrompt, message);
            using var response = await OllamaRequest.PostAsync(http.CreateClient(OllamaPhotoReader.ClientName), root, "/api/chat", body, options.Value.KeepAlive, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                LogStatus(logger, (int)response.StatusCode);
                return null;
            }
            return await OllamaRequest.AnswerAsync(response, cts.Token) is { } answer ? Read(answer, shows) : null;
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

    /// <summary>Checks the model's JSON and keeps only what fits; null when it isn't the shape asked for.</summary>
    public static ClothingReading? Read(string json, ClothingPhoto shows)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
        if (o is null) return null;

        string? Text(string field, int max)
        {
            var s = o[field] is JsonValue v && v.TryGetValue<string>(out var t) ? string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : "";
            // Overlong text is a model rambling, not a label.
            return s.Length == 0 || s.Length > max || OllamaPhotoReader.Placeholder(s) ? null : s;
        }

        var unsure = (o["unsure"] as JsonArray ?? []).Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "")
            .Where((shows == ClothingPhoto.Piece ? PieceFields : TagFields).Contains).ToHashSet(StringComparer.Ordinal);
        var brand = Text(ClosetFields.Brand, ClothingItem.BrandLength);
        if (shows == ClothingPhoto.Tag)
        {
            var size = ClothingSizes.Clean(Text(ClosetFields.Size, ClothingItem.SizeLength));
            var material = Text(ClosetFields.Material, ClothingItem.MaterialLength);
            if (brand is null) unsure.Remove(ClosetFields.Brand);
            if (size is null) unsure.Remove(ClosetFields.Size);
            if (material is null) unsure.Remove(ClosetFields.Material);
            return new ClothingReading { Brand = brand, Size = size, Material = material, Unsure = [.. unsure] };
        }

        // A logo is easy to misread and easy to make up, so a brand read off the piece is always worth a look.
        if (brand is null) unsure.Remove(ClosetFields.Brand);
        else unsure.Add(ClosetFields.Brand);
        return new ClothingReading
        {
            Kind = Pick<ClothingKind>(Text(ClosetFields.Kind, 30)),
            Color = Pick<ClothingColor>(Text(ClosetFields.Color, 30)),
            SecondColor = Pick<ClothingColor>(Text(ClosetFields.SecondColor, 30)),
            Pattern = Pick<ClothingPattern>(Text(ClosetFields.Pattern, 30)),
            Brand = brand,
            Unsure = [.. unsure],
        };
    }

    private static readonly string[] PieceFields = [ClosetFields.Kind, ClosetFields.Color, ClosetFields.SecondColor, ClosetFields.Pattern, ClosetFields.Brand];
    private static readonly string[] TagFields = [ClosetFields.Brand, ClosetFields.Size, ClosetFields.Material];

    /// <summary>LightBlue ↔ "light_blue", the way the model sees the choices.</summary>
    private static string Word<T>(T value) where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static T? Pick<T>(string? word) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (string.Equals(Word(value), word, StringComparison.OrdinalIgnoreCase)) return value;
        }
        return null;
    }

    private static JsonObject OneOf(IEnumerable<string> words) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. words.Select(w => (JsonNode)w)]) };
    private static JsonObject ListOf(IEnumerable<string> words) => new() { ["type"] = "array", ["items"] = OneOf(words) };

    private static JsonObject PieceSchema() => Schema(new JsonObject
    {
        [ClosetFields.Kind] = OneOf(Enum.GetValues<ClothingKind>().Select(Word)),
        [ClosetFields.Color] = OneOf(Enum.GetValues<ClothingColor>().Select(Word)),
        [ClosetFields.SecondColor] = OneOf(Enum.GetValues<ClothingColor>().Select(Word).Prepend("none")),
        [ClosetFields.Pattern] = OneOf(Enum.GetValues<ClothingPattern>().Select(Word)),
        [ClosetFields.Brand] = OllamaRequest.StringSchema(),
        ["unsure"] = ListOf(PieceFields),
    });

    private static JsonObject TagSchema() => Schema(new JsonObject
    {
        [ClosetFields.Brand] = OllamaRequest.StringSchema(),
        [ClosetFields.Size] = OllamaRequest.StringSchema(),
        [ClosetFields.Material] = OllamaRequest.StringSchema(),
        ["unsure"] = ListOf(TagFields),
    });

    private static JsonObject Schema(JsonObject fields) => new()
    {
        ["type"] = "object",
        ["required"] = new JsonArray([.. fields.Select(f => (JsonNode)f.Key)]),
        ["properties"] = fields,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closet reader: the local model answered {Status}; trying again later.")]
    private static partial void LogStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closet reader: no answer within {Seconds}s; trying again later.")]
    private static partial void LogTimeout(ILogger logger, int seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closet reader: the local model couldn't be used ({Error}); trying again later.")]
    private static partial void LogFailed(ILogger logger, string error);
}
