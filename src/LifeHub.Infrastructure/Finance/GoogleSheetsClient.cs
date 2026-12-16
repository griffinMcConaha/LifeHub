using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LifeHub.Infrastructure.Finance;

/// <summary>The fields LifeHub needs from a Google Cloud service-account key file.</summary>
public sealed record ServiceAccountKey(
    [property: JsonPropertyName("client_email")] string ClientEmail,
    [property: JsonPropertyName("private_key")] string PrivateKey,
    [property: JsonPropertyName("token_uri")] string? TokenUri)
{
    /// <summary>Throws <see cref="InvalidOperationException"/>, with a message fit to show the owner, when the key can't be used.</summary>
    public static ServiceAccountKey Parse(string json)
    {
        ServiceAccountKey? key;
        try
        {
            key = JsonSerializer.Deserialize<ServiceAccountKey>(json);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("The Google service-account key isn't valid JSON. Download a new key file from Google Cloud.");
        }
        if (key is null) throw new InvalidOperationException("The Google service-account key is empty.");
        if (string.IsNullOrWhiteSpace(key.ClientEmail) || string.IsNullOrWhiteSpace(key.PrivateKey))
            throw new InvalidOperationException("The Google service-account key needs client_email and private_key.");
        try
        {
            using var rsa = System.Security.Cryptography.RSA.Create();
            rsa.ImportFromPem(key.PrivateKey);
        }
        catch (Exception e) when (e is ArgumentException or System.Security.Cryptography.CryptographicException)
        {
            throw new InvalidOperationException("The Google service-account key's private_key can't be read. Download a new key file from Google Cloud.");
        }
        return key;
    }
}

/// <summary>
/// A small Google Sheets v4 client: a service account signs a JWT and trades it for an access
/// token (cached until shortly before it expires), then reads ranges and writes single cells.
/// No Google SDK: the two calls it needs are simple, and this keeps the dependency list short.
/// </summary>
public sealed class GoogleSheetsClient(HttpClient http, ServiceAccountKey key, TimeProvider clock)
{
    public const string SheetsBase = "https://sheets.googleapis.com/v4/spreadsheets/";
    public const string DefaultTokenUri = GoogleTokenSource.DefaultTokenUri;
    private const string Scope = "https://www.googleapis.com/auth/spreadsheets";

    private readonly GoogleTokenSource _tokens = new(http, key, Scope, clock);

    public string ServiceAccountEmail => key.ClientEmail;

    /// <summary>Reads several ranges in one call. Values are as the sheet shows them (formatted).</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>> BatchGetAsync(string spreadsheetId, IEnumerable<string> ranges, CancellationToken ct)
    {
        var query = string.Join("&", ranges.Select(r => "ranges=" + Uri.EscapeDataString(r)));
        var url = $"{SheetsBase}{Uri.EscapeDataString(spreadsheetId)}/values:batchGet?{query}&valueRenderOption=FORMATTED_VALUE&majorDimension=ROWS";
        using var response = await SendAsync(HttpMethod.Get, url, null, ct);
        var body = await response.Content.ReadFromJsonAsync<BatchGetResponse>(ct) ?? new BatchGetResponse(null);
        var result = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var range in body.ValueRanges ?? [])
        {
            result[TabName(range.Range)] = ToGrid(range.Values);
        }
        return result;
    }

    /// <summary>Reads one range, formatted or as formulas (to check a cell isn't one before writing).</summary>
    public async Task<IReadOnlyList<IReadOnlyList<string>>> GetAsync(string spreadsheetId, string range, bool formulas, CancellationToken ct)
    {
        var url = $"{SheetsBase}{Uri.EscapeDataString(spreadsheetId)}/values/{Uri.EscapeDataString(range)}?valueRenderOption={(formulas ? "FORMULA" : "FORMATTED_VALUE")}";
        using var response = await SendAsync(HttpMethod.Get, url, null, ct);
        var body = await response.Content.ReadFromJsonAsync<ValueRange>(ct);
        return ToGrid(body?.Values);
    }

    /// <summary>Writes values as if typed by the owner (so "TRUE" ticks a checkbox and dropdowns validate).</summary>
    public async Task UpdateAsync(string spreadsheetId, string range, IReadOnlyList<IReadOnlyList<object>> values, CancellationToken ct)
    {
        var url = $"{SheetsBase}{Uri.EscapeDataString(spreadsheetId)}/values/{Uri.EscapeDataString(range)}?valueInputOption=USER_ENTERED";
        var payload = JsonContent.Create(new { range, majorDimension = "ROWS", values });
        using var response = await SendAsync(HttpMethod.Put, url, payload, ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            response.Dispose();
            throw new SheetsException(status, status switch
            {
                403 => $"Google refused access. Share the sheet with {key.ClientEmail} (Editor for writes, Viewer to read).",
                404 => "Google can't find that spreadsheet. Check Finance:SpreadsheetId.",
                400 => "Google didn't accept the request (a tab may have been renamed).",
                _ => $"Google Sheets answered {status}.",
            });
        }
        return response;
    }

    private Task<string> TokenAsync(CancellationToken ct) => _tokens.TokenAsync(ct);

    internal string SignedAssertion(DateTimeOffset now) => _tokens.SignedAssertion(now);

    /// <summary>"'Recurring Bills'!A1:P400" → "Recurring Bills".</summary>
    internal static string TabName(string? range)
    {
        if (string.IsNullOrEmpty(range)) return "";
        var bang = range.LastIndexOf('!');
        var tab = bang < 0 ? range : range[..bang];
        return tab.Trim('\'').Replace("''", "'", StringComparison.Ordinal);
    }

    private static List<IReadOnlyList<string>> ToGrid(List<List<JsonElement>>? values) =>
        (values ?? []).Select(row => (IReadOnlyList<string>)row.Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : c.ToString()).ToList()).ToList();

    private sealed record BatchGetResponse([property: JsonPropertyName("valueRanges")] List<ValueRange>? ValueRanges);

    private sealed record ValueRange(
        [property: JsonPropertyName("range")] string? Range,
        [property: JsonPropertyName("values")] List<List<JsonElement>>? Values);
}

public sealed class SheetsException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
