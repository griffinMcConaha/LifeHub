using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Web.MediaVault;

/// <summary>URLs for MediaVault pages and for covers served from our own storage.</summary>
public static class MediaUrls
{
    public const string FilesPrefix = "/media-files/";

    public static string? Cover(Release release, bool thumbnail = true) => File(release.CoverPath, thumbnail);

    public static string? File(string? relativePath, bool thumbnail = false) =>
        relativePath is null ? null : FilesPrefix + relativePath + (thumbnail ? "?size=thumb" : "");

    public static string Item(string groupKey) => "/media/item/" + Uri.EscapeDataString(groupKey);
}
