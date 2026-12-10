using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// A service account's access token for one scope: a signed JWT traded for a token, cached until a
/// minute before it expires. Sheets and Calendar each have their own, so each asks only for what
/// it uses.
/// </summary>
public sealed class GoogleTokenSource(HttpClient http, ServiceAccountKey key, string scope, TimeProvider clock)
{
    public const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public string ServiceAccountEmail => key.ClientEmail;

    /// <summary>Throws <see cref="SheetsException"/> when Google refuses the key.</summary>
    public async Task<string> TokenAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && clock.GetUtcNow() < _expires) return _token;
            using var form = new FormUrlEncodedContent(
            [
                new("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"),
                new("assertion", SignedAssertion(clock.GetUtcNow())),
            ]);
            using var response = await http.PostAsync(key.TokenUri ?? DefaultTokenUri, form, ct);
            if (!response.IsSuccessStatusCode)
                throw new SheetsException((int)response.StatusCode, "Google didn't accept the service-account key. Check it hasn't been deleted or rotated.");
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
                ?? throw new SheetsException(0, "Google sent an empty token response.");
            _token = token.AccessToken;
            // Renew a minute early so a request never goes out with an expiring token.
            _expires = clock.GetUtcNow().AddSeconds(Math.Max(60, token.ExpiresIn) - 60);
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal string SignedAssertion(DateTimeOffset now)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = key.ClientEmail,
            scope,
            aud = key.TokenUri ?? DefaultTokenUri,
            iat = now.ToUnixTimeSeconds(),
            exp = now.AddHours(1).ToUnixTimeSeconds(),
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(key.PrivateKey);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{claims}.{B64(signature)}";
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
