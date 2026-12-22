using LifeHub.Core.Common;

namespace LifeHub.Core.Closet;

public sealed record ClosetSection(ClothingGroup Group, IReadOnlyList<ClothingItem> Items);

/// <summary>Names, sections and filters for the Closet page.</summary>
public static class ClosetViews
{
    public static ClothingGroup GroupOf(ClothingKind kind) => kind switch
    {
        ClothingKind.Tee or ClothingKind.LongSleeve or ClothingKind.Polo or ClothingKind.Shirt or ClothingKind.Jersey => ClothingGroup.Tops,
        ClothingKind.Sweater or ClothingKind.Hoodie or ClothingKind.Jacket or ClothingKind.Coat => ClothingGroup.Layers,
        ClothingKind.Jeans or ClothingKind.Pants or ClothingKind.Joggers or ClothingKind.Shorts => ClothingGroup.Bottoms,
        ClothingKind.Sneakers or ClothingKind.Boots or ClothingKind.DressShoes or ClothingKind.Sandals => ClothingGroup.Shoes,
        _ => ClothingGroup.Extras,
    };

    public static string Label(ClothingKind kind) => kind switch
    {
        ClothingKind.Tee => "T-shirt",
        ClothingKind.LongSleeve => "Long-sleeve tee",
        ClothingKind.Shirt => "Button-up shirt",
        ClothingKind.DressShoes => "Dress shoes",
        ClothingKind.Other => "Something else",
        _ => kind.ToString(),
    };

    public static string Label(ClothingColor color) => color == ClothingColor.LightBlue ? "Light blue" : color.ToString();

    /// <summary>The owner's name for it, or one made from the details: "Navy plaid button-up shirt".</summary>
    public static string NameOf(ClothingItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!string.IsNullOrWhiteSpace(item.Name)) return item.Name;
        if (item.Kind == ClothingKind.Other && item.Color is null) return "New piece";
        var parts = new List<string>();
        if (item.Color is { } c) parts.Add(Label(c));
        if (item.Pattern is { } p and not ClothingPattern.Solid) parts.Add(p.ToString());
        parts.Add(item.Kind switch
        {
            ClothingKind.Other => "piece",
            ClothingKind.Tee => "T-shirt",
            _ => Label(item.Kind).ToLowerInvariant(),
        });
        // Only the first word is capitalized; "T-shirt" keeps its T.
        return Phrases.Capitalize(string.Join(' ', parts.Select((w, i) => i == 0 || w == "T-shirt" ? w : w.ToLowerInvariant())));
    }

    /// <summary>Whether the reader was unsure of a field, for a piece still to check.</summary>
    public static bool IsUnsure(ClothingItem item, string field)
    {
        ArgumentNullException.ThrowIfNull(item);
        return !item.Checked && (item.Unsure ?? "").Split(',').Contains(field, StringComparer.Ordinal);
    }

    /// <summary>Ready for the owner to look at: not checked yet, and nothing still being read.</summary>
    public static bool ToCheck(ClothingItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item is { Checked: false, Reading: false };
    }

    /// <summary>A checked piece that would have a size but has none. Belts and hats often don't, so extras are left out.</summary>
    public static bool MissingSize(ClothingItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Checked && item.Size is null && GroupOf(item.Kind) != ClothingGroup.Extras;
    }

    /// <summary>Every word typed has to appear somewhere in the piece's details.</summary>
    public static bool Matches(ClothingItem item, string? search)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(search)) return true;
        var text = string.Join(' ', NameOf(item), Label(item.Kind), item.Color is { } c ? Label(c) : "", item.SecondColor is { } s ? Label(s) : "",
            item.Pattern?.ToString(), item.Brand, item.Size, item.Material, item.Notes);
        return search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tops first, then what goes over and under them; pieces of one kind together, by color.</summary>
    public static IReadOnlyList<ClosetSection> Sections(IEnumerable<ClothingItem> items) =>
    [
        .. items.GroupBy(i => GroupOf(i.Kind)).OrderBy(g => g.Key)
            .Select(g => new ClosetSection(g.Key, [.. g.OrderBy(i => i.Kind).ThenBy(i => i.Color ?? (ClothingColor)int.MaxValue).ThenBy(NameOf, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id)])),
    ];

    /// <summary>Sizes already used for this kind of piece, most common first, so a size is typed once and picked after that.</summary>
    public static IReadOnlyList<string> SizesFor(ClothingKind kind, IEnumerable<ClothingItem> items) =>
    [
        .. items.Where(i => i is { Checked: true, Size: not null } && GroupOf(i.Kind) == GroupOf(kind))
            .GroupBy(i => i.Size!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count(i => i.Kind == kind)).ThenByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().Size!).Take(8),
    ];
}
