using System.Globalization;
using System.Text;

namespace LifeHub.Core.Common;

public static class TextNormalizer
{
    /// <summary>Upper-cases and strips diacritics ("Björk" → "BJORK") while keeping one char per input char where possible.</summary>
    public static string Fold(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
            var baseChar = decomposed.FirstOrDefault(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
            sb.Append(char.ToUpperInvariant(baseChar == default ? ch : baseChar));
        }
        return sb.ToString();
    }

    /// <summary>Key for comparing names loosely: folded, "the " prefix removed, punctuation and spaces dropped.</summary>
    public static string LooseKey(string value)
    {
        var folded = Fold(value.Trim());
        if (folded.StartsWith("THE ", StringComparison.Ordinal)) folded = folded[4..];
        var sb = new StringBuilder(folded.Length);
        foreach (var ch in folded)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch == '&') sb.Append("AND");
        }
        return sb.ToString();
    }
}
