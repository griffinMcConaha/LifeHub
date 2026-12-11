using System.Security.Cryptography;
using System.Text;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External.Fakes;

namespace LifeHub.Infrastructure.MediaVault.Photos;

/// <summary>
/// The offline photo reader for tests and the public demo. It never looks at the picture: it
/// "reads" one of the fictional sample pressings, chosen from the photo's bytes so the same photo
/// always gives the same reading. A photo carrying the text <c>LIFEHUB-FIXTURE:&lt;key&gt;</c>
/// (tests) reads as that pressing; <c>LIFEHUB-FIXTURE:none</c> reads as nothing.
/// </summary>
public sealed class FakeRecordPhotoReader(TimeSpan? latency = null) : IRecordPhotoReader
{
    public const string Marker = "LIFEHUB-FIXTURE:";
    private readonly TimeSpan _latency = latency ?? TimeSpan.FromMilliseconds(700);

    public PhotoReaderState State => PhotoReaderState.Ready;
    public string Name => "sample reader (demo, no model)";

    public async Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        await Task.Delay(_latency, cancellationToken);
        var pressing = Choose(photo.Bytes, hint == PhotoSubject.Runout, out var none);
        if (none || pressing is null) return new PhotoReading { ReadBy = Name };

        if (hint == PhotoSubject.Runout)
        {
            return new PhotoReading
            {
                Subject = PhotoSubject.Runout,
                Runouts = pressing.Runouts
                    .Select((r, i) => new RunoutSideReading(SideOf(r.Description, i), r.Value, ReadValue.Medium))
                    .ToList(),
                ReadBy = Name,
            };
        }

        // A back sleeve: everything printed on it. The demo shows the full flow without a model.
        return new PhotoReading
        {
            Subject = hint == PhotoSubject.Unknown ? PhotoSubject.BackSleeve : hint,
            Artist = new ReadValue(pressing.Artist, ReadValue.High),
            Title = new ReadValue(pressing.Title, ReadValue.High),
            Label = new ReadValue(pressing.Label, ReadValue.Medium),
            CatalogNumber = new ReadValue(pressing.CatalogNumber, ReadValue.Medium),
            Barcode = new ReadValue(pressing.Barcode, ReadValue.Medium),
            FormatHints = [pressing.FormatDisplay],
            ReadBy = Name,
        };
    }

    private static FixturePressing? Choose(byte[] bytes, bool needsRunouts, out bool none)
    {
        none = false;
        var text = Encoding.ASCII.GetString(bytes);
        var at = text.IndexOf(Marker, StringComparison.Ordinal);
        if (at >= 0)
        {
            var key = new string(text[(at + Marker.Length)..].TakeWhile(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            if (key == "none")
            {
                none = true;
                return null;
            }
            return FixtureCatalog.Pressings.FirstOrDefault(p => p.Key == key);
        }
        var music = FixtureCatalog.Pressings.Where(p => p.MediaType == Core.MediaVault.MediaType.Music && (!needsRunouts || p.Runouts.Length > 0)).ToList();
        var hash = SHA256.HashData(bytes);
        return music[BitConverter.ToUInt16(hash, 0) % music.Count];
    }

    private static string SideOf(string? description, int index) =>
        description is { } d && d.StartsWith("Side ", StringComparison.Ordinal) && d.Length > 5 ? d[5].ToString() : ((char)('A' + index)).ToString();
}
