namespace LifeHub.Web.Shell;

/// <summary>The palette's word matching: every word typed must appear somewhere, in any order.</summary>
public static class PaletteSearch
{
    public static string[] Words(string query) =>
        (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool Matches(string hay, string[] words) =>
        words.Length > 0 && words.All(w => hay.Contains(w, StringComparison.CurrentCultureIgnoreCase));

    public static string Hay(params string?[] parts) => string.Join(' ', parts.OfType<string>());
}
