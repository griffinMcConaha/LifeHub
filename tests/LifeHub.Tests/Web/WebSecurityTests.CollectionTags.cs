using System.Net;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Tests.Web;

/// <summary>Collection stickers through the real pipeline (decision 064): /t/{code}.</summary>
public sealed partial class WebSecurityTests
{
    [Fact]
    public async Task A_sticker_link_needs_sign_in_and_comes_back_to_itself_afterwards()
    {
        var tag = await _factory.Services.GetRequiredService<CollectionTagService>().CreateAsync(TagCollection.Vinyl);

        var response = await Client().GetAsync("/t/" + tag.Code);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith("/account/login", new Uri(new Uri("https://localhost"), location).PathAndQuery, StringComparison.Ordinal);
        Assert.Contains("ReturnUrl=%2Ft%2F" + tag.Code, location, StringComparison.Ordinal);
        Assert.Null((await _factory.Services.GetRequiredService<CollectionTagService>().FindAsync(tag.Code))!.LastTappedAt);
    }

    // One signed-in test, not two: this class shares one app, and sign-in posts are
    // limited to RateLimiting.SignInPostsPerMinute from one address.
    [Fact]
    public async Task A_sticker_link_opens_its_collection_follows_a_change_and_an_unknown_one_asks_to_be_set_up()
    {
        var tags = _factory.Services.GetRequiredService<CollectionTagService>();
        var tag = await tags.CreateAsync(TagCollection.Vinyl);
        var client = await SignedInClientAsync();

        var first = await client.GetAsync("/t/" + tag.Code);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/media?tab=music&format=vinyl", first.Headers.Location!.OriginalString);
        Assert.Contains("no-store", first.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.NotNull((await tags.FindAsync(tag.Code))!.LastTappedAt);

        await tags.UpdateAsync(tag.Id, TagCollection.Games, null);
        var second = await client.GetAsync("/t/" + tag.Code.ToUpperInvariant());
        Assert.Equal("/media?tab=games", second.Headers.Location!.OriginalString);

        var page = await client.GetAsync(second.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        // A sticker that isn't set up opens the tags page, and a bad code is not found.
        var unknown = await client.GetAsync("/t/WXYZ23");
        Assert.Equal(HttpStatusCode.Redirect, unknown.StatusCode);
        Assert.Equal("/media/tags?code=wxyz23", unknown.Headers.Location!.OriginalString);

        var setUp = await client.GetStringAsync("/media/tags?code=wxyz23");
        Assert.Contains("Open a collection", setUp, StringComparison.Ordinal);
        Assert.Contains("This sticker isn't set up yet", setUp, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/t/no-such")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/t/a")).StatusCode);
    }
}
