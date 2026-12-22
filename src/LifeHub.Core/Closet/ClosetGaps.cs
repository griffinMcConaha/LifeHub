using LifeHub.Core.Common;

namespace LifeHub.Core.Closet;

/// <summary>
/// Something the closet is short of, with the count behind it. <paramref name="Key"/> stays the same while the gap does, so
/// one that was put away stays away. <paramref name="Task"/> is what "Add to my tasks" would add.
/// </summary>
public sealed record ClosetGap(string Key, string Title, string Detail, string Task);

/// <summary>
/// Gaps counted from checked pieces. Each says what's missing and what that means for getting dressed; none names a
/// product or a shop, and having one of something is only a gap when it can't get through its rest days.
/// </summary>
public static class ClosetGaps
{
    /// <summary>With fewer checked pieces than this, most "gaps" are clothes that haven't been photographed yet.</summary>
    public const int MinPieces = 10;

    private const int MinSized = 5;
    private const double MostlyOneSize = 0.6;

    /// <param name="Enough">Fewer than this is thin; 1 when a single one does the job.</param>
    private sealed record Need(string Key, string Plural, string Singular, ClothingKind[] Kinds, int Enough, string WithNone, Func<int, string>? WithFew = null);

    private static readonly Need[] Needs =
    [
        new("tops", "tops", "top", [ClothingKind.Tee, ClothingKind.LongSleeve, ClothingKind.Polo, ClothingKind.Shirt, ClothingKind.Jersey], 7,
            "There's nothing to start an outfit with.", n => $"The same one comes around every {Days(n)}."),
        new("bottoms", "pairs of long pants", "pair of long pants", [ClothingKind.Jeans, ClothingKind.Pants, ClothingKind.Joggers], 3,
            "Below 68° there's nothing for your legs.", n => $"The same pair comes around every {Days(n)}."),
        new("layers", "sweaters or hoodies", "sweater or hoodie", [ClothingKind.Sweater, ClothingKind.Hoodie], 2,
            "On a cold day there's nothing to wear under a coat.", _ => "When it's in the wash, a cold day has no warm layer."),
        new("coat", "coats or jackets", "coat or jacket", [ClothingKind.Coat, ClothingKind.Jacket], 1, "Below 40° every outfit stops at a sweater."),
        new("shorts", "shorts", "pair of shorts", [ClothingKind.Shorts], 1, "At 80° and up, you're in long pants."),
        new("everyday-shoes", "sneakers or boots", "pair of sneakers or boots", [ClothingKind.Sneakers, ClothingKind.Boots], 1, "Everyday outfits have no shoes."),
        new("dressy-top", "button-up shirts", "button-up shirt", [ClothingKind.Shirt], 1, "There's no shirt to dress up in."),
        new("dressy-bottom", "pants that aren't jeans", "pair of pants that aren't jeans", [ClothingKind.Pants], 1, "Dressing up means jeans."),
        new("dressy-shoes", "dress shoes", "pair of dress shoes", [ClothingKind.DressShoes], 1, "Dressing up means sneakers or boots."),
    ];

    private static string Days(int n) => n == 1 ? "day" : $"{n} days";

    /// <summary>Clothes first, sizes last; none until there are enough checked pieces to count.</summary>
    public static IReadOnlyList<ClosetGap> Find(IReadOnlyCollection<ClothingItem> closet)
    {
        ArgumentNullException.ThrowIfNull(closet);
        var items = closet.Where(i => i.Checked).ToList();
        if (items.Count < MinPieces) return [];
        var gaps = new List<ClosetGap>();
        foreach (var need in Needs)
        {
            var have = items.Count(i => need.Kinds.Contains(i.Kind));
            if (have == 0) gaps.Add(new($"closet-gap-{need.Key}-none", $"No {need.Plural}", need.WithNone, $"Decide whether to get a {need.Singular}"));
            else if (have < need.Enough) gaps.Add(new($"closet-gap-{need.Key}-few", $"Only {have} {(have == 1 ? need.Singular : need.Plural)}", need.WithFew!(have), $"Decide whether to get another {need.Singular}"));
        }
        gaps.AddRange(Sizes(items));
        return gaps;
    }

    /// <summary>Pieces in another size than most of their kind: maybe outgrown, maybe just cut differently.</summary>
    private static IEnumerable<ClosetGap> Sizes(List<ClothingItem> items)
    {
        // Letter sizes only for tops and layers: a dress shirt's 15.5 32/33 isn't a different size from an M.
        (string Key, string What, ClothingGroup[] Groups, Func<string, bool> Counts)[] parts =
        [
            ("tops", "tops and layers", [ClothingGroup.Tops, ClothingGroup.Layers], s => !char.IsDigit(s[0]) || s.EndsWith("XL", StringComparison.OrdinalIgnoreCase)),
            ("bottoms", "pants and shorts", [ClothingGroup.Bottoms], s => char.IsDigit(s[0])),
            ("shoes", "shoes", [ClothingGroup.Shoes], s => char.IsDigit(s[0])),
        ];
        foreach (var (key, what, groups, counts) in parts)
        {
            var sized = items.Where(i => groups.Contains(ClosetViews.GroupOf(i.Kind)) && i.Size is { Length: > 0 } s && counts(s))
                .Select(i => (Item: i, Size: Comparable(i.Size!, key))).ToList();
            if (sized.Count < MinSized) continue;
            var usual = sized.GroupBy(x => x.Size, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First();
            if (usual.Count() < sized.Count * MostlyOneSize) continue;
            var others = sized.Where(x => !string.Equals(x.Size, usual.Key, StringComparison.OrdinalIgnoreCase)).Select(x => x.Item).OrderBy(i => i.Id).ToList();
            if (others.Count == 0) continue;
            var names = others.Take(4).Select(i => $"{ClosetViews.NameOf(i)} ({i.Size})").ToList();
            if (others.Count > names.Count) names.Add($"{others.Count - names.Count} more");
            // The pieces are part of the key, so a new odd one out shows even after an earlier list was put away.
            yield return new($"closet-gap-size-{key}-{string.Join('-', others.Take(12).Select(i => i.Id))}", $"{Phrases.Capitalize(Phrases.Count(others.Count, "piece"))} in another size",
                $"{usual.Count()} of your {sized.Count} {what} with a size are {usual.Key}. {Phrases.Join(names)} {(others.Count == 1 ? "isn't" : "aren't")}, so see whether {(others.Count == 1 ? "it still fits" : "they still fit")}.",
                $"Try on the {what} in another size");
        }
    }

    /// <summary>For pants the waist is what fits or doesn't: 32x30 and 32x32 count as one size.</summary>
    private static string Comparable(string size, string part) => part == "bottoms" ? size.Split('x', 'X')[0].Trim() : size.Trim();
}
