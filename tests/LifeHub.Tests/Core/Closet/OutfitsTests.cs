using LifeHub.Core.Closet;

namespace LifeHub.Tests.Core.Closet;

public sealed class OutfitsTests
{
    private static readonly DateOnly Day = new(2026, 12, 22);
    private static readonly Dictionary<int, DateOnly> NeverWorn = [];

    private static ClothingItem Piece(int id, ClothingKind kind, ClothingColor? color = null, ClothingPattern pattern = ClothingPattern.Solid, string? name = null) =>
        new() { Id = id, Kind = kind, Color = color, Pattern = pattern, Name = name, Checked = true };

    private static readonly List<ClothingItem> Closet =
    [
        Piece(1, ClothingKind.Tee, ClothingColor.White), Piece(2, ClothingKind.Tee, ClothingColor.Black, ClothingPattern.Graphic),
        Piece(3, ClothingKind.Shirt, ClothingColor.Red, ClothingPattern.Plaid), Piece(4, ClothingKind.Shirt, ClothingColor.LightBlue),
        Piece(5, ClothingKind.Sweater, ClothingColor.Gray), Piece(6, ClothingKind.Hoodie, ClothingColor.Navy), Piece(7, ClothingKind.Coat, ClothingColor.Black),
        Piece(8, ClothingKind.Jeans, ClothingColor.Blue), Piece(9, ClothingKind.Pants, ClothingColor.Tan), Piece(10, ClothingKind.Shorts, ClothingColor.Gray),
        Piece(11, ClothingKind.Sneakers, ClothingColor.White), Piece(12, ClothingKind.DressShoes, ClothingColor.Brown), Piece(13, ClothingKind.Jersey, ClothingColor.Burgundy, name: "Cavs jersey"),
    ];

    private static IReadOnlyList<Outfit> Ideas(WearDay day, int count = 3) => Outfits.Suggest(Closet, NeverWorn, day, count).Outfits;

    [Fact]
    public void A_cold_day_gets_a_layer_and_a_coat_and_a_hot_one_neither()
    {
        var cold = Ideas(new(Day, WeatherBand.Cold));
        Assert.Equal(3, cold.Count);
        Assert.All(cold, o =>
        {
            Assert.Contains(o.Pieces, p => p.Kind is ClothingKind.Sweater or ClothingKind.Hoodie);
            Assert.Contains(o.Pieces, p => p.Kind == ClothingKind.Coat);
            Assert.DoesNotContain(o.Pieces, p => p.Kind == ClothingKind.Shorts);
        });

        var hot = Ideas(new(Day, WeatherBand.Hot));
        Assert.All(hot, o => Assert.DoesNotContain(o.Pieces, p => ClosetViews.GroupOf(p.Kind) == ClothingGroup.Layers));
        Assert.Contains(hot[0].Pieces, p => p.Kind == ClothingKind.Shorts);
    }

    [Fact]
    public void Work_leaves_out_graphic_tees_jerseys_hoodies_and_shorts()
    {
        foreach (var weather in Enum.GetValues<WeatherBand>())
            Assert.DoesNotContain(Ideas(new(Day, weather, Occasion.Work), 20).SelectMany(o => o.Pieces),
                p => p.Kind is ClothingKind.Jersey or ClothingKind.Hoodie or ClothingKind.Shorts || (p.Kind == ClothingKind.Tee && p.Pattern == ClothingPattern.Graphic));
    }

    [Fact]
    public void Dressing_up_reaches_for_the_shirt_pants_and_dress_shoes()
    {
        var best = Ideas(new(Day, WeatherBand.Mild, Occasion.DressedUp))[0].Pieces.Select(p => p.Kind).ToList();
        Assert.Contains(ClothingKind.Shirt, best);
        Assert.Contains(ClothingKind.Pants, best);
        Assert.Contains(ClothingKind.DressShoes, best);
    }

    [Fact]
    public void Every_idea_has_another_top_and_the_same_day_gives_the_same_ideas()
    {
        var day = new WearDay(Day, WeatherBand.Cool);
        var ideas = Ideas(day, 10);
        Assert.Equal(ideas.Count, ideas.Select(o => o.Pieces[0].Id).Distinct().Count());
        Assert.Equal(ideas.Select(o => string.Join(',', o.Pieces.Select(p => p.Id))), Ideas(day, 10).Select(o => string.Join(',', o.Pieces.Select(p => p.Id))));
        // Asking for more keeps the ones already showing.
        Assert.Equal(Ideas(day).Select(o => o.Pieces[0].Id), ideas.Take(3).Select(o => o.Pieces[0].Id));
    }

    [Fact]
    public void The_first_ideas_dont_all_use_one_pair_of_pants() =>
        Assert.True(Ideas(new(Day, WeatherBand.Cool)).Select(o => o.Pieces[1].Id).Distinct().Count() > 1);

    [Fact]
    public void A_big_closet_is_still_instant()
    {
        var big = Enumerable.Range(0, 600).Select(i => Piece(i + 1, Enum.GetValues<ClothingKind>()[i % Enum.GetValues<ClothingKind>().Length], (ClothingColor)(i % 10))).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(3, Outfits.Suggest(big, NeverWorn, new(Day, WeatherBand.Cold)).Outfits.Count);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 3000);
    }

    [Fact]
    public void A_top_worn_yesterday_goes_to_the_back_of_the_line()
    {
        var day = new WearDay(Day, WeatherBand.Mild);
        var first = Ideas(day)[0].Pieces[0];
        var worn = new Dictionary<int, DateOnly> { [first.Id] = Day.AddDays(-1) };
        var after = Outfits.Suggest(Closet, worn, day, 20).Outfits;
        Assert.Equal(first.Id, after[^1].Pieces[0].Id);
        Assert.Equal("You wore this top yesterday.", after[^1].Why);
    }

    [Fact]
    public void A_cavs_game_brings_out_the_jersey()
    {
        var best = Ideas(new(Day, WeatherBand.Cold, CavsGame: true))[0];
        Assert.Equal(13, best.Pieces[0].Id);
        Assert.Equal("For the game.", best.Why);
    }

    [Fact]
    public void Two_patterns_or_two_loud_colors_count_against_each_other()
    {
        var plaid = Piece(1, ClothingKind.Shirt, ClothingColor.Red, ClothingPattern.Plaid);
        Assert.True(Outfits.Together([plaid, Piece(2, ClothingKind.Pants, ClothingColor.Tan)]) > Outfits.Together([plaid, Piece(3, ClothingKind.Pants, ClothingColor.Green)]));
        Assert.True(Outfits.Together([plaid, Piece(2, ClothingKind.Pants, ClothingColor.Tan)]) > Outfits.Together([plaid, Piece(3, ClothingKind.Pants, ClothingColor.Tan, ClothingPattern.Camo)]));
        Assert.Equal(0, Outfits.Together([plaid, Piece(4, ClothingKind.Jeans, ClothingColor.Blue)]));
    }

    [Fact]
    public void What_the_closet_cant_cover_is_said_and_half_an_outfit_isnt_an_idea()
    {
        var topsOnly = Outfits.Suggest([Closet[0]], NeverWorn, new(Day, WeatherBand.Cold));
        Assert.Empty(topsOnly.Outfits);
        Assert.Equal([OutfitPart.Bottom, OutfitPart.Shoes, OutfitPart.Layer, OutfitPart.Outerwear], topsOnly.Missing);

        var noShoes = Outfits.Suggest([Closet[0], Closet[7]], NeverWorn, new(Day, WeatherBand.Warm));
        Assert.Equal([1, 8], Assert.Single(noShoes.Outfits).Pieces.Select(p => p.Id));
        Assert.Equal([OutfitPart.Shoes], noShoes.Missing);
    }

    [Fact]
    public void Pieces_still_to_check_are_left_out()
    {
        var unchecked1 = Piece(1, ClothingKind.Tee);
        unchecked1.Checked = false;
        Assert.Empty(Outfits.Suggest([unchecked1, Closet[7]], NeverWorn, new(Day, WeatherBand.Warm)).Outfits);
    }

    [Theory]
    [InlineData("Sam's wedding", "Work", Occasion.DressedUp)]
    [InlineData("Lunch", "Work", Occasion.Work)]
    [InlineData("Work out", "Lunch", Occasion.Everyday)]
    [InlineData("Workshop at the library", "Lunch", Occasion.Everyday)]
    public void The_calendar_sets_the_occasion(string first, string second, Occasion expected) =>
        Assert.Equal(expected, WearDays.OccasionFor([new(first, "9:00 AM"), new(second, "1:00 PM")]).Occasion);

    [Fact]
    public void The_reason_names_what_set_it() =>
        Assert.Equal((Occasion.Work, "Work, 8:30 AM"), WearDays.OccasionFor([new("Work", "8:30 AM")]));
}
