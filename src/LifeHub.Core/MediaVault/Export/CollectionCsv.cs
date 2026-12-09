using System.Globalization;
using System.Text;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.MediaVault.Export;

/// <summary>One row per owned copy, RFC 4180 quoting, UTF-8 with BOM so spreadsheets read accents.</summary>
public static class CollectionCsv
{
    public static readonly string[] Header =
    [
        "Artist", "Title", "Label", "Catalog #", "Format", "Media grade", "Sleeve grade",
        "Shelf", "Price paid", "Added", "Discogs release ID",
    ];

    public static string Write(IEnumerable<Copy> copies)
    {
        ArgumentNullException.ThrowIfNull(copies);
        var sb = new StringBuilder();
        AppendRow(sb, Header);
        foreach (var copy in copies.OrderBy(c => c.Release?.Artists.FirstOrDefault()?.Artist?.SortName).ThenBy(c => c.Release?.Title))
        {
            var r = copy.Release ?? throw new InvalidOperationException("Copy.Release must be loaded for export.");
            AppendRow(sb,
            [
                r.ArtistDisplay,
                r.Title,
                r.LabelName ?? "",
                r.CatalogNumber ?? "",
                FormatOf(r),
                copy.MediaCondition is null ? "" : Grades.Info(copy.MediaCondition.Value).Abbreviation,
                copy.SleeveCondition is null ? "" : Grades.Info(copy.SleeveCondition.Value).Abbreviation,
                copy.Shelf ?? "",
                copy.PricePaid?.ToString("0.00", CultureInfo.InvariantCulture) ?? "",
                copy.AddedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.DiscogsReleaseId?.ToString(CultureInfo.InvariantCulture) ?? "",
            ]);
        }
        return sb.ToString();
    }

    private static string FormatOf(Release r)
    {
        var media = r.Media.Count;
        var name = r.Format.ToString();
        return media > 1 ? $"{media} × {name}" : name;
    }

    private static void AppendRow(StringBuilder sb, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Escape(fields[i]));
        }
        sb.Append("\r\n");
    }

    internal static string Escape(string value)
    {
        // Neutralise spreadsheet formula injection ("=HYPERLINK(...)") as OWASP recommends.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0], StringComparison.Ordinal) && !IsNumber(value))
        {
            value = "'" + value;
        }
        var needsQuotes = value.AsSpan().IndexOfAny(",\"\r\n") >= 0;
        return needsQuotes ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static bool IsNumber(string value) => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
}
