using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public sealed class PriceWatchRulesTests
{
    [Theory]
    [InlineData(40, 45, null, false)]   // above the target
    [InlineData(40, 40, null, true)]    // right at it
    [InlineData(40, 35, null, true)]
    [InlineData(40.0, 35.0, 35.0, false)]     // already alerted at this price
    [InlineData(40.0, 36.0, 35.0, false)]     // a little higher than the alert, still under: no new alert
    [InlineData(40.0, 30.0, 35.0, true)]      // a further drop
    public void An_alert_goes_out_once_per_drop(double target, double price, double? alerted, bool expected) =>
        Assert.Equal(expected, PriceWatchRules.ShouldAlert((decimal)target, (decimal)price, (decimal?)alerted));

    [Fact]
    public void No_price_never_alerts() => Assert.False(PriceWatchRules.ShouldAlert(40, null, null));

    [Fact]
    public void Going_back_above_the_target_rearms_the_alert()
    {
        Assert.Null(PriceWatchRules.KeepAlerted(40, 45, 35));
        Assert.Null(PriceWatchRules.KeepAlerted(40, null, 35));
        Assert.Equal(35, PriceWatchRules.KeepAlerted(40, 38, 35));
    }

    [Theory]
    [InlineData("1145360", 1145360)]
    [InlineData("https://store.steampowered.com/app/1145360/Hades/", 1145360)]
    [InlineData("store.steampowered.com/app/2344520", 2344520)]
    [InlineData("https://steamdb.info/app/1145360/", 1145360)]
    [InlineData("Hades", null)]
    [InlineData("", null)]
    [InlineData("0", null)]
    public void A_steam_app_id_comes_from_the_number_or_the_store_link(string input, int? expected) =>
        Assert.Equal(expected, PriceWatchRules.SteamAppId(input));

    [Theory]
    [InlineData("LEGO Icons 10333 Barad-dur New Sealed", "LEGO 10333", true)]
    [InlineData("lego 10333 the lord of the rings barad dûr", "LEGO 10333", true)]
    [InlineData("LEGO 10333 Barad-dur INSTRUCTIONS ONLY", "LEGO 10333", false)]
    [InlineData("LEGO 10333 Barad-dur Box Only no bricks", "LEGO 10333", false)]
    [InlineData("LEGO 10332 Medieval Town Square", "LEGO 10333", false)]
    [InlineData("LEGO 103330 parts", "LEGO 10333", false)]   // whole words only
    [InlineData("Mario Kart World - Nintendo Switch 2 - Brand New", "Mario Kart World Switch 2", true)]
    [InlineData("Mario Kart World Switch 2 CASE ONLY no game", "Mario Kart World Switch 2", false)]
    public void A_listing_is_the_thing_only_when_every_word_matches_and_it_is_not_a_part(string title, string query, bool expected) =>
        Assert.Equal(expected, PriceWatchRules.ListingMatches(title, query));

    [Fact]
    public void A_set_number_alone_searches_for_lego() =>
        Assert.Equal("LEGO 10333", PriceWatchRules.EbayQuery(new PriceWatch { Name = "Barad-dûr", Kind = PriceWatchKind.Lego, SearchWords = " 10333 " }));

    [Fact]
    public void Prices_far_below_the_target_are_not_trusted()
    {
        Assert.False(PriceWatchRules.Plausible(9.99m, 100));
        Assert.True(PriceWatchRules.Plausible(20m, 100));
    }

    [Fact]
    public void The_cheapest_quote_in_the_watch_currency_wins()
    {
        var best = PriceWatchRules.Cheapest([
            new PriceQuote(30, "USD", "A", null, null),
            new PriceQuote(10, "EUR", "B", null, null),
            null,
            new PriceQuote(25, "usd", "C", null, null),
        ], "USD");
        Assert.Equal("C", best!.Source);
    }

    [Fact]
    public void The_status_line_says_how_far_from_the_target()
    {
        var w = new PriceWatch { Name = "Hades", TargetPrice = 15, Price = 12.49m, PriceSource = "Steam" };
        Assert.Equal("$12.49 on Steam, $2.51 under your target", PriceWatchRules.Status(w));
        w.Price = 24.99m;
        Assert.Equal("$24.99 on Steam, $9.99 above your target", PriceWatchRules.Status(w));
        w.Price = null;
        w.CheckProblem = "Steam prices need an IsThereAnyDeal API key on the server";
        Assert.Equal(w.CheckProblem, PriceWatchRules.Status(w));
    }
}
