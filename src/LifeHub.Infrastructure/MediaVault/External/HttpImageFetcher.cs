using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// Downloads a cover once, server-side, so the browser never loads images from another site.
/// URLs come from API responses, so only HTTPS on known image hosts is fetched (no requests to
/// internal addresses), redirects are followed by hand and re-checked, and size is capped.
/// </summary>
public sealed class HttpImageFetcher(HttpClient http) : IImageFetcher
{
    public const long MaxBytes = 15 * 1024 * 1024;
    private const int MaxRedirects = 5;

    private static readonly string[] AllowedHosts = ["coverartarchive.org", "archive.org", "i.discogs.com", "img.discogs.com", "st.discogs.com", "covers.openlibrary.org", "image.tmdb.org",
        // Game box art from UPCitemdb points at the big retailers' image servers.
        "walmartimages.com", "m.media-amazon.com", "images-na.ssl-images-amazon.com", "pisces.bbystatic.com", "target.scene7.com", "media.gamestop.com"];

    public static bool IsAllowed(Uri url) =>
        url.IsAbsoluteUri
        && url.Scheme == Uri.UriSchemeHttps
        && url.IsDefaultPort
        && AllowedHosts.Any(h => url.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    public async Task<StoredImage?> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowed(current)) return null;
            using var response = await http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }
            if (!response.IsSuccessStatusCode) return null;

            var type = response.Content.Headers.ContentType?.MediaType;
            if (type is not ("image/jpeg" or "image/png" or "image/webp" or "image/gif")) return null;
            if (response.Content.Headers.ContentLength > MaxBytes) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxBytes) return null;
                buffer.Write(chunk, 0, read);
            }
            return new StoredImage(buffer.ToArray(), type);
        }
        return null;
    }
}
