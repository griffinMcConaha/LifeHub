namespace LifeHub.Core.Common;

/// <summary>Tidies what someone typed before it's saved.</summary>
public static class TypedText
{
    /// <summary>Without spaces around it, or null when there's nothing there.</summary>
    public static string? OrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The same, cut to the most the column holds.</summary>
    public static string? OrNull(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : Trimmed(value, max);

    /// <summary>Without spaces around it, cut to the most the column holds.</summary>
    public static string Trimmed(string value, int max)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
