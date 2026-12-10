using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Streaming;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class BuyNextPricesTests
{
    [Fact]
    public async Task The_matching_vinyl_release_is_priced_and_an_unknown_album_says_so()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var prices = new BuyNextPrices(new FakeDiscogsClient(TimeSpan.Zero), cache, NullLogger<BuyNextPrices>.Instance);

        var result = await prices.CheckAsync([
            new BuyNextHint("Monsoon Letters", "Saffron Tide", 9, ["played through 3 times"]),
            new BuyNextHint("Nowhere Album", "Nobody", 5, ["saved on Spotify"]),
        ]);

        var monsoon = result.Single(p => p.Album == "Monsoon Letters");
        Assert.NotNull(monsoon.Lowest);
        Assert.True(monsoon.ForSale > 0);
        var nowhere = result.Single(p => p.Album == "Nowhere Album");
        Assert.Null(nowhere.DiscogsReleaseId);
        Assert.Null(nowhere.Lowest);
    }
}
