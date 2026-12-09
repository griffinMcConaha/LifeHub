using System.Net;
using LifeHub.Web.Startup;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LifeHub.Tests.Web;

public sealed class RateLimitingTests
{
    private static HttpClient Client(ShortcutsApiTests.AppFactory app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    [Fact]
    public async Task Sign_in_posts_are_limited_but_page_views_are_not()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        var client = Client(app);

        for (var i = 0; i < RateLimiting.SignInPostsPerMinute; i++)
        {
            var allowed = await client.PostAsync("/account/login", new FormUrlEncodedContent([new("Input.Email", "x@example.org"), new("Input.Password", "wrong-password-here")]));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        var blocked = await client.PostAsync("/account/login", new FormUrlEncodedContent([new("Input.Email", "x@example.org")]));
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.NotNull(blocked.Headers.RetryAfter);
        Assert.Contains("Too many attempts", await blocked.Content.ReadAsStringAsync());

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.GetAsync("/account/login")).StatusCode);
    }

    [Fact]
    public async Task The_api_answers_429_in_json_when_flooded()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        var client = Client(app);

        HttpResponseMessage last = null!;
        for (var i = 0; i <= RateLimiting.ApiCallsPerMinute; i++) last = await client.GetAsync("/api/v1/pick");

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.Equal("application/json", last.Content.Headers.ContentType?.MediaType);
    }
}
