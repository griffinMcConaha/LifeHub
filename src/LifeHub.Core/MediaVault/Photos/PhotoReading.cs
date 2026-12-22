using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Core.MediaVault.Photos;

/// <summary>What a photo seems to show. Decides which of the copy's photo fields it can fill.</summary>
public enum PhotoSubject
{
    Unknown,
    FrontCover,
    BackSleeve,
    Label,
    Runout,
}

/// <summary>One value read off a photo, with how sure the reader was (0 to 1).</summary>
public sealed record ReadValue(string Text, double Confidence)
{
    public const double High = 0.9, Medium = 0.6, Low = 0.3;

    /// <summary>On-device barcode decoding checks the digits, so it is as sure as it gets.</summary>
    public const double Exact = 1.0;
}

/// <summary>The dead-wax text read for one side.</summary>
public sealed record RunoutSideReading(string Side, string Text, double Confidence);

/// <summary>
/// Everything a reader could make out on a photo of a record. Every field is optional: a reader
/// leaves out what it can't read rather than guess. A reading only ever suggests searches; it
/// never picks a pressing.
/// </summary>
public sealed record PhotoReading
{
    public ReadValue? Artist { get; init; }
    public ReadValue? Title { get; init; }
    public ReadValue? Label { get; init; }
    public ReadValue? CatalogNumber { get; init; }
    public ReadValue? Barcode { get; init; }
    /// <summary>Format words printed on it ("LP", "33 ⅓ RPM", "Stereo", "2 × LP").</summary>
    public IReadOnlyList<string> FormatHints { get; init; } = [];
    public IReadOnlyList<RunoutSideReading> Runouts { get; init; } = [];
    public PhotoSubject Subject { get; init; } = PhotoSubject.Unknown;
    /// <summary>Who read it, shown to the owner ("barcode on this device", "qwen3-vl:2b-instruct", "sample reader").</summary>
    public string ReadBy { get; init; } = "";

    public static PhotoReading Empty { get; } = new();

    public bool HasAnything =>
        Artist is not null || Title is not null || Label is not null || CatalogNumber is not null || Barcode is not null || Runouts.Count > 0;

    /// <summary>
    /// Combines two readings (sleeve and label, or a device barcode and a model reading). Each
    /// field keeps the surer value; runout sides are merged by side.
    /// </summary>
    public static PhotoReading Merge(PhotoReading a, PhotoReading b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        static ReadValue? Pick(ReadValue? x, ReadValue? y) => x is null ? y : y is null ? x : y.Confidence > x.Confidence ? y : x;
        var runouts = a.Runouts.Concat(b.Runouts)
            .GroupBy(r => r.Side, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.MaxBy(r => r.Confidence)!)
            .OrderBy(r => r.Side, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new PhotoReading
        {
            Artist = Pick(a.Artist, b.Artist),
            Title = Pick(a.Title, b.Title),
            Label = Pick(a.Label, b.Label),
            CatalogNumber = Pick(a.CatalogNumber, b.CatalogNumber),
            Barcode = Pick(a.Barcode, b.Barcode),
            FormatHints = a.FormatHints.Concat(b.FormatHints).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Runouts = runouts,
            Subject = a.Subject != PhotoSubject.Unknown ? a.Subject : b.Subject,
            ReadBy = string.Join(" + ", new[] { a.ReadBy, b.ReadBy }.Where(s => s.Length > 0).Distinct(StringComparer.Ordinal)),
        };
    }

    /// <summary>A barcode decoded on the device: exact, nothing else read.</summary>
    public static PhotoReading FromDeviceBarcode(string digits) => new()
    {
        Barcode = Barcodes.Clean(digits) is { } clean ? new ReadValue(clean, ReadValue.Exact) : null,
        ReadBy = "barcode on this device",
    };
}

public enum PhotoReaderState
{
    /// <summary>No reader set up: only barcodes decoded on the device are used.</summary>
    Off,
    Ready,
}

/// <summary>
/// Reads the printed text off a photo of a record: artist, title, label, catalog number, barcode
/// digits, format words and runout text. Implementations: a local vision model through Ollama,
/// and an offline fake for tests and the demo. A reader only reads; LifeHub does the searching.
/// </summary>
public interface IRecordPhotoReader
{
    PhotoReaderState State { get; }

    /// <summary>Shown next to a reading, e.g. the model's name.</summary>
    string Name { get; }

    /// <summary>
    /// Reads one photo. <paramref name="hint"/> says what the owner said it shows (Unknown when they
    /// didn't). Returns null when the reader couldn't be used (timeout, unreachable, unreadable
    /// answer), so the caller falls back to the barcode or to Match later.
    /// </summary>
    Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken);

    /// <summary>
    /// The same reading when nobody is watching (Match later), so a slow reader may take longer
    /// before giving up. A reader that is never slow just reads.
    /// </summary>
    Task<PhotoReading?> ReadInBackgroundAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) =>
        ReadAsync(photo, hint, cancellationToken);

    /// <summary>
    /// Gets the reader ready ahead of a photo (a local model takes seconds to load). Best effort:
    /// never throws, and a reader with nothing to load does nothing.
    /// </summary>
    Task WarmUpAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
