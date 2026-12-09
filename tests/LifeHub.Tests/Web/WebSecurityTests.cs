using System.Net;
using System.Text.RegularExpressions;
using LifeHub.Web.Startup;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Tests.Web;

/// <summary>Sign-in, sign-out and headers, through the real pipeline.</summary>
public sealed partial class WebSecurityTests : IClassFixture<ShortcutsApiTests.AppFactory>
{
    private const string Email = "owner@example.com";
    private const string Password = "a-long-test-password";
    private readonly ShortcutsApiTests.AppFactory _factory;

    public WebSecurityTests(ShortcutsApiTests.AppFactory factory) => _factory = factory;

    [Theory]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("/library", "/library")]
    [InlineData("library?sort=artist", "/library?sort=artist")]
    [InlineData("/item/12#tracks", "/item/12#tracks")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("\\\\evil.example", "/")]
    [InlineData("/\t/evil.example", "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("javascript:alert(1)", "/")]
    [InlineData("/ /evil.example", "/")]
    public void Return_urls_stay_on_this_site(string? input, string expected) =>
        Assert.Equal(expected, ReturnUrls.Safe(input));

    [Fact]
    public async Task Sign_out_needs_the_page_token()
    {
        var client = await SignedInClientAsync();

        // A cross-site form can send the cookies but not the token.
        var forged = await client.PostAsync("/account/logout", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);

        var settings = await client.GetStringAsync("/settings");
        var real = await client.PostAsync("/account/logout", new FormUrlEncodedContent([new("__RequestVerificationToken", Token(settings, "/account/logout"))]));
        Assert.Equal(HttpStatusCode.Redirect, real.StatusCode);
        var after = await client.GetAsync("/settings");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.StartsWith("/account/login", after.Headers.Location!.PathAndQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pages_carry_security_headers_and_cover_files_keep_their_sandbox()
    {
        var client = Client();
        var page = await client.GetAsync("/account/login");
        Assert.Equal("DENY", page.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        var csp = page.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self';", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("wss://localhost", csp, StringComparison.Ordinal);

        var signedIn = await SignedInClientAsync();
        var storage = Path.Combine(_factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<LifeHub.Infrastructure.Options.LifeHubOptions>>().Value.StoragePath, "covers");
        Directory.CreateDirectory(storage);
        await File.WriteAllTextAsync(Path.Combine(storage, "x.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        var file = await signedIn.GetAsync("/media-files/covers/x.svg");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Contains("sandbox", file.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cover_files_need_sign_in_and_cannot_leave_storage()
    {
        var anonymous = await Client().GetAsync("/media-files/covers/x.svg");
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);

        var client = await SignedInClientAsync();
        foreach (var path in new[] { "covers/../../test.db", "covers/%2e%2e/%2e%2e/test.db", "keys/key.xml", "covers/..%5c..%5ctest.db" })
        {
            var response = await client.GetAsync("/media-files/" + path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task Exports_need_sign_in_and_are_never_cached()
    {
        foreach (var path in new[] { "/export/lifeos.json", "/export/tasks.csv", "/export/mediavault.json" })
            Assert.Equal(HttpStatusCode.Redirect, (await Client().GetAsync(path)).StatusCode);

        var client = await SignedInClientAsync();
        var json = await client.GetAsync("/export/lifeos.json");
        Assert.Equal(HttpStatusCode.OK, json.StatusCode);
        Assert.Contains("no-store", json.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"format\": \"lifehub-lifeos-export\"", await json.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.StartsWith("lifeos-", json.Content.Headers.ContentDisposition!.FileName!.Trim('"'), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/export/tasks.csv")).StatusCode);
    }

    [Fact]
    public async Task The_app_manifest_and_its_icons_load_without_sign_in()
    {
        var client = Client();
        var manifest = await client.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, manifest.StatusCode);
        Assert.Equal("application/manifest+json", manifest.Content.Headers.ContentType?.MediaType);

        using var doc = System.Text.Json.JsonDocument.Parse(await manifest.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Equal("standalone", root.GetProperty("display").GetString());
        var icons = root.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("src").GetString()!).ToList();
        Assert.Contains(root.GetProperty("icons").EnumerateArray(), i => i.GetProperty("purpose").GetString() == "maskable");
        foreach (var src in icons.Append("/icons/apple-touch-icon.png"))
        {
            var icon = await client.GetAsync(src);
            Assert.True(icon.StatusCode == HttpStatusCode.OK, src);
            Assert.Equal("image/png", icon.Content.Headers.ContentType?.MediaType);
        }
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<HttpClient> SignedInClientAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            if (await users.FindByEmailAsync(Email) is null)
            {
                var created = await users.CreateAsync(new IdentityUser { UserName = Email, Email = Email }, Password);
                Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            }
        }

        var client = Client();
        var login = await client.GetStringAsync("/account/login");
        var response = await client.PostAsync("/account/login", new FormUrlEncodedContent(
        [
            new("_handler", "login"),
            new("__RequestVerificationToken", Token(login, null)),
            new("Input.Email", Email),
            new("Input.Password", Password),
            new("Input.RememberMe", "false"),
        ]));
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK, response.StatusCode.ToString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);
        return client;
    }

    /// <summary>The antiforgery token of the form posting to <paramref name="action"/> (or the first form).</summary>
    private static string Token(string html, string? action)
    {
        var start = action is null ? 0 : html.IndexOf($"action=\"{action}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No form for {action}");
        var match = TokenInput().Match(html, start);
        Assert.True(match.Success, "No antiforgery token in the page");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" (?:type=\"hidden\" )?value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();
}
