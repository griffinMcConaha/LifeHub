namespace LifeHub.Web.Startup;

/// <summary>Where to go after sign-in: only a path on this site, never another host.</summary>
public static class ReturnUrls
{
    /// <summary>
    /// Accepts "/library" or the base-relative "library"; anything that a browser could read as
    /// another host ("//x", "/\x", "\\x", tabs or newlines that browsers strip, a scheme) gives "/".
    /// </summary>
    public static string Safe(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        if (url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\')) return "/";
        var path = url.StartsWith('/') ? url : "/" + url;
        if (path.StartsWith("//", StringComparison.Ordinal)) return "/";
        // "library:x" style values (a scheme) are not paths on this site.
        var firstSegment = path[1..].Split('/', '?', '#')[0];
        if (firstSegment.Contains(':', StringComparison.Ordinal)) return "/";
        return path;
    }
}
