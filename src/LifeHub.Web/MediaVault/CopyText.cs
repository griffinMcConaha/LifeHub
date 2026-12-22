using System.Globalization;
using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Web.MediaVault;

/// <summary>Short descriptions of a copy that more than one page shows.</summary>
public static class CopyText
{
    /// <summary>Which pressing it is, as far as it's known: "US, 1977, BSK 3010".</summary>
    public static string Pressing(Release release)
    {
        ArgumentNullException.ThrowIfNull(release);
        return string.Join(", ", new[] { release.Country, release.Year?.ToString(CultureInfo.InvariantCulture), release.CatalogNumber }.OfType<string>());
    }
}
