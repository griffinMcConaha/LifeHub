using System.Text.RegularExpressions;

namespace LifeHub.Core.Closet;

/// <summary>How the day feels, warmest first. Bands rather than degrees, since that's how people dress.</summary>
public enum WeatherBand
{
    Hot,
    Warm,
    Mild,
    Cool,
    Cold,
}

public enum Occasion
{
    Everyday,
    Work,
    DressedUp,
}

/// <summary>The parts of an outfit, in the order they're put on.</summary>
public enum OutfitPart
{
    Top,
    Bottom,
    Shoes,
    Layer,
    Outerwear,
}

/// <summary>The day being dressed for.</summary>
public sealed record WearDay(DateOnly Date, WeatherBand Weather, Occasion Occasion = Occasion.Everyday, bool CavsGame = false, bool Wet = false);

/// <summary>One idea: the pieces, and a short reason when there's one worth saying.</summary>
public sealed record Outfit(IReadOnlyList<ClothingItem> Pieces, string? Why);

/// <summary>Ideas for a day, best first, and the parts the closet has nothing for.</summary>
public sealed record OutfitIdeas(IReadOnlyList<Outfit> Outfits, IReadOnlyList<OutfitPart> Missing);

/// <summary>
/// Puts outfits together from checked pieces with fixed rules, no model: what suits the weather and the occasion, what
/// hasn't been worn lately, and colors that go together. The same closet, day and choices always give the same ideas.
/// </summary>
public static partial class Outfits
{
    /// <summary>How many days a piece rests before it's suggested freely again. Coats aren't washed between wears.</summary>
    public static int RestDays(OutfitPart part) => part switch
    {
        OutfitPart.Top => 7,
        OutfitPart.Bottom or OutfitPart.Layer => 3,
        OutfitPart.Shoes => 1,
        _ => 0,
    };

    /// <summary>What a day calls for. On a mild day a layer is a good idea, not a must.</summary>
    public static IReadOnlyList<OutfitPart> Needs(WeatherBand weather) => weather switch
    {
        WeatherBand.Hot or WeatherBand.Warm or WeatherBand.Mild => [OutfitPart.Top, OutfitPart.Bottom, OutfitPart.Shoes],
        WeatherBand.Cool => [OutfitPart.Top, OutfitPart.Bottom, OutfitPart.Shoes, OutfitPart.Layer],
        _ => [OutfitPart.Top, OutfitPart.Bottom, OutfitPart.Shoes, OutfitPart.Layer, OutfitPart.Outerwear],
    };

    /// <summary>Whether a piece can be that part of an outfit on that day.</summary>
    public static bool Suits(ClothingItem item, OutfitPart part, WeatherBand weather, Occasion occasion)
    {
        ArgumentNullException.ThrowIfNull(item);
        var everyday = occasion == Occasion.Everyday;
        var summer = weather is WeatherBand.Hot or WeatherBand.Warm;
        return part switch
        {
            OutfitPart.Top => item.Kind switch
            {
                // Tees are fine for work unless they're graphic; nobody dresses up in one.
                ClothingKind.Tee => everyday || (occasion == Occasion.Work && item.Pattern is not ClothingPattern.Graphic),
                ClothingKind.LongSleeve => weather != WeatherBand.Hot && occasion != Occasion.DressedUp,
                ClothingKind.Jersey => everyday,
                ClothingKind.Shirt => weather != WeatherBand.Hot || !everyday,
                ClothingKind.Polo => true,
                _ => false,
            },
            OutfitPart.Bottom => item.Kind switch
            {
                ClothingKind.Jeans or ClothingKind.Pants => true,
                ClothingKind.Joggers => everyday && weather != WeatherBand.Hot,
                ClothingKind.Shorts => everyday && summer,
                _ => false,
            },
            OutfitPart.Shoes => item.Kind switch
            {
                ClothingKind.Sneakers => true,
                ClothingKind.Boots => weather != WeatherBand.Hot,
                ClothingKind.DressShoes => !everyday,
                ClothingKind.Sandals => everyday && summer,
                _ => false,
            },
            OutfitPart.Layer => item.Kind switch
            {
                ClothingKind.Sweater => true,
                ClothingKind.Hoodie => everyday,
                // Under a coat it's the wrong layer, so on a cold day a jacket goes on the outside instead.
                ClothingKind.Jacket => weather != WeatherBand.Cold,
                _ => false,
            },
            OutfitPart.Outerwear => item.Kind is ClothingKind.Jacket or ClothingKind.Coat,
            _ => false,
        };
    }

    /// <summary>
    /// Up to <paramref name="count"/> ideas, each with a different top. <paramref name="lastWorn"/> holds the last day each
    /// piece was worn, for the pieces that have one.
    /// </summary>
    public static OutfitIdeas Suggest(IReadOnlyList<ClothingItem> closet, IReadOnlyDictionary<int, DateOnly> lastWorn, WearDay day, int count = 3)
    {
        ArgumentNullException.ThrowIfNull(closet);
        ArgumentNullException.ThrowIfNull(lastWorn);
        ArgumentNullException.ThrowIfNull(day);

        List<(ClothingItem Item, double Score)> For(OutfitPart part) =>
        [
            .. closet.Where(i => i.Checked && Suits(i, part, day.Weather, day.Occasion))
                .Select(i => (Item: i, Score: OwnScore(i, part, lastWorn, day)))
                .OrderByDescending(x => x.Score).ThenBy(x => x.Item.Id).Take(MaxPerPart),
        ];

        var tops = For(OutfitPart.Top);
        var bottoms = For(OutfitPart.Bottom);
        var rest = new[] { OutfitPart.Layer, OutfitPart.Outerwear, OutfitPart.Shoes }.ToDictionary(p => p, For);
        var needs = Needs(day.Weather);
        var missing = needs.Where(p => (p switch { OutfitPart.Top => tops, OutfitPart.Bottom => bottoms, _ => rest[p] }).Count == 0).ToList();
        // Half an outfit isn't an idea: without a top or something for the legs there's nothing to build on.
        if (tops.Count == 0 || bottoms.Count == 0) return new([], missing);

        var wanted = needs.Append(day.Weather == WeatherBand.Mild ? OutfitPart.Layer : OutfitPart.Shoes).Distinct()
            .Where(p => p is not (OutfitPart.Top or OutfitPart.Bottom) && rest[p].Count > 0).OrderBy(p => p == OutfitPart.Shoes).ToList();
        var ideas = new List<(Outfit Outfit, double Score, int Bottom)>();
        foreach (var top in tops)
        {
            foreach (var bottom in bottoms)
            {
                List<ClothingItem> pieces = [top.Item, bottom.Item];
                var score = top.Score + bottom.Score + Together(pieces);
                foreach (var part in wanted)
                {
                    // Each further part is the one that goes best with what's already on.
                    var (item, own) = rest[part].Where(r => !pieces.Contains(r.Item)).OrderByDescending(r => r.Score + Together([.. pieces, r.Item])).FirstOrDefault();
                    if (item is null) continue;
                    score += own + Together([.. pieces, item]) - Together(pieces);
                    pieces.Add(item);
                }
                ideas.Add((new(pieces, Why(top.Item, lastWorn, day)), score, bottom.Item.Id));
            }
        }

        // Each top once, and other pants beat a slightly better match with a pair that's already in an idea.
        var picked = new List<(Outfit Outfit, double Score, int Bottom)>();
        while (picked.Count < count && ideas.Count > 0)
        {
            var next = ideas.OrderByDescending(i => i.Score - (picked.Any(p => p.Bottom == i.Bottom) ? 2 : 0)).ThenBy(i => i.Outfit.Pieces[0].Id).ThenBy(i => i.Bottom).First();
            picked.Add(next);
            ideas.RemoveAll(i => i.Outfit.Pieces[0].Id == next.Outfit.Pieces[0].Id);
        }
        return new([.. picked.Select(p => p.Outfit)], missing);
    }

    /// <summary>Enough choice for any closet, and it keeps a big one instant.</summary>
    private const int MaxPerPart = 24;

    private static double OwnScore(ClothingItem item, OutfitPart part, IReadOnlyDictionary<int, DateOnly> lastWorn, WearDay day)
    {
        double score = 0;
        if (lastWorn.TryGetValue(item.Id, out var worn))
        {
            var days = day.Date.DayNumber - worn.DayNumber;
            var restDays = RestDays(part);
            // A piece still resting is possible, just late in the line; long unworn ones slowly move up.
            score += days < restDays ? -2.0 * (restDays - days) : Math.Min(days, 40) / 20.0;
        }
        else
        {
            score += 1;
        }
        score += (day.Occasion, item.Kind) switch
        {
            (Occasion.DressedUp, ClothingKind.Shirt or ClothingKind.Pants) => 3,
            (Occasion.DressedUp, ClothingKind.DressShoes) => 4,
            (Occasion.DressedUp, ClothingKind.Sneakers or ClothingKind.Jeans) => -2,
            (Occasion.Work, ClothingKind.Shirt or ClothingKind.Polo or ClothingKind.Pants) => 1,
            _ => 0,
        };
        if (day.Weather == WeatherBand.Hot && item.Kind is ClothingKind.Shorts) score += 3;
        if (day.Weather == WeatherBand.Cold && item.Kind is ClothingKind.Coat or ClothingKind.Boots) score += 1;
        if (day.Wet && item.Kind is ClothingKind.Boots) score += 2;
        if (day.CavsGame && ForCavs(item)) score += 8;
        // Turns otherwise equal pieces around from day to day.
        return score + ((item.Id * 7) + (day.Date.DayNumber * 3)) % 10 / 10.0;
    }

    /// <summary>Colors that go with any other. Light blue is one the way shirts are worn.</summary>
    private static readonly ClothingColor[] Neutrals =
        [ClothingColor.LightBlue, ClothingColor.Black, ClothingColor.White, ClothingColor.Gray, ClothingColor.Navy, ClothingColor.Tan, ClothingColor.Cream, ClothingColor.Brown];

    /// <summary>How well pieces go together: zero is fine, below is worse. Shoes only count for color clashes.</summary>
    internal static double Together(IReadOnlyList<ClothingItem> pieces)
    {
        double score = 0;
        // Blue jeans go with everything, like a neutral.
        var loud = pieces.Where(p => p.Color is { } c && !Neutrals.Contains(c) && p.Kind != ClothingKind.Jeans).Select(p => p.Color!.Value).Distinct().Count();
        if (loud > 1) score -= 3 * (loud - 1);
        if (loud == 1 && pieces.Any(p => p.Color == ClothingColor.Multicolor)) score -= 1;
        var patterned = pieces.Count(p => p.Pattern is not (null or ClothingPattern.Solid));
        if (patterned > 1) score -= 3 * (patterned - 1);
        var top = pieces.FirstOrDefault(p => ClosetViews.GroupOf(p.Kind) == ClothingGroup.Tops);
        var bottom = pieces.FirstOrDefault(p => ClosetViews.GroupOf(p.Kind) == ClothingGroup.Bottoms);
        if (top?.Color is { } t && bottom?.Color is { } b)
        {
            if (t == b && t != ClothingColor.Black) score -= 2;
            if ((t, b) is (ClothingColor.Navy, ClothingColor.Black) or (ClothingColor.Black, ClothingColor.Navy)) score -= 1;
        }
        return score;
    }

    private static string? Why(ClothingItem top, IReadOnlyDictionary<int, DateOnly> lastWorn, WearDay day)
    {
        if (day.CavsGame && ForCavs(top)) return "For the game.";
        if (!lastWorn.TryGetValue(top.Id, out var worn)) return null;
        var days = day.Date.DayNumber - worn.DayNumber;
        return days switch
        {
            <= 0 => null,
            1 => "You wore this top yesterday.",
            _ => $"You last wore this top {days} days ago.",
        };
    }

    private static bool ForCavs(ClothingItem item) => CavsWords().IsMatch(string.Join(' ', item.Name, item.Brand, item.Notes));

    [GeneratedRegex(@"\b(cavs|cavaliers)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CavsWords();
}
