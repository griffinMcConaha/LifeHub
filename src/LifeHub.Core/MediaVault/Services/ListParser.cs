using System.Text.RegularExpressions;

namespace LifeHub.Core.MediaVault.Services;

public sealed record ListLine(int LineNumber, string Raw, string? Artist, string? Title)
{
    public bool IsValid => Artist is not null && Title is not null;
    public string? Error => IsValid ? null : "Use “Artist – Title”.";
}

/// <summary>
/// Parses a pasted list, one "Artist – Title" per line. The separator is an en dash or em dash
/// (spaced or not) or a hyphen with spaces around it, so "Jay-Z - The Blueprint" splits correctly.
/// </summary>
public static partial class ListParser
{
    public static IReadOnlyList<ListLine> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var result = new List<ListLine>();
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i].Trim();
            if (raw.Length == 0 || raw.StartsWith('#')) continue;
            result.Add(ParseLine(i + 1, raw));
        }
        return result;
    }

    public static ListLine ParseLine(int lineNumber, string raw)
    {
        var cleaned = Bullet().Replace(raw.Trim(), "");
        var match = Separator().Match(cleaned);
        if (!match.Success) return new ListLine(lineNumber, raw, null, null);
        var artist = Clean(cleaned[..match.Index]);
        var title = Clean(cleaned[(match.Index + match.Length)..]);
        return artist.Length == 0 || title.Length == 0
            ? new ListLine(lineNumber, raw, null, null)
            : new ListLine(lineNumber, raw, artist, title);
    }

    private static string Clean(string s) => s.Trim().Trim('"', '“', '”', '\'').Trim();

    // en dash / em dash with optional spaces, or a hyphen with whitespace on both sides.
    [GeneratedRegex(@"\s*[–—]\s*|\s+-\s+")]
    private static partial Regex Separator();

    // "1. ", "12) ", "- ", "* ", "• " list markers.
    [GeneratedRegex(@"^(\d+[.)]\s+|[-*•]\s+)")]
    private static partial Regex Bullet();
}
