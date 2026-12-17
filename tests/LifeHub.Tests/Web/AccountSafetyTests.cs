using System.Net;
using System.Text.RegularExpressions;
using LifeHub.Web.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Web;

/// <summary>Decision 065: no lockout anyone can trigger, trusted proxies only, change password, sign out everywhere.</summary>
public sealed partial class AccountSafetyTests
{
    private const string Email = "owner@example.com";
    private const string Password = "a-long-test-password";
    private const string NewPassword = "another-long-password";
    private const string Attacker = "203.0.113.7";
    private const string Owner = "198.51.100.20";
    private const string Caddy = "172.18.0.3";

    [Fact]
    public async Task Wrong_passwords_pause_the_address_they_came_from_not_the_account()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        await using var factory = WithPeers(app);
        await CreateOwnerAsync(factory);

        var attacker = Client(factory, Attacker);
        for (var i = 0; i < SignInGuard.FailuresPerAddress; i++)
            Assert.Contains("That email and password", await SignInAsync(attacker, "wrong-password-" + i), StringComparison.Ordinal);

        Assert.Contains("Too many wrong passwords", await SignInAsync(attacker, Password), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, (await attacker.GetAsync("/settings")).StatusCode);

        var owner = Client(factory, Owner);
        await SignInAsync(owner, Password);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task A_device_that_signed_in_before_is_never_paused()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        await using var factory = WithPeers(app);
        await CreateOwnerAsync(factory);

        // The owner and the guesser share an address (one phone carrier, one café).
        var owner = Client(factory, Owner);
        await SignInAsync(owner, Password);
        var settings = await owner.GetStringAsync("/settings");
        Assert.Equal(HttpStatusCode.Redirect, (await owner.PostAsync("/account/logout", Form(("__RequestVerificationToken", Token(settings, "/account/logout"))))).StatusCode);

        var guesser = Client(factory, Owner);
        for (var i = 0; i < SignInGuard.FailuresPerAddress; i++) await SignInAsync(guesser, "wrong-password-" + i);
        Assert.Contains("Too many wrong passwords", await SignInAsync(guesser, Password), StringComparison.Ordinal);

        await SignInAsync(owner, Password);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task Forwarded_addresses_count_only_when_they_come_through_the_proxy()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        await using var factory = WithPeers(app);
        await CreateOwnerAsync(factory);

        // Straight from the internet, a made-up X-Forwarded-For is ignored: every guess is the same address.
        for (var i = 0; i < SignInGuard.FailuresPerAddress; i++)
            await SignInAsync(Client(factory, Attacker, forwardedFor: $"198.51.100.{100 + i}"), "wrong-password-" + i);
        Assert.Contains("Too many wrong passwords", await SignInAsync(Client(factory, Attacker, forwardedFor: "198.51.100.99"), Password), StringComparison.Ordinal);

        // Through Caddy, the forwarded address is the real one, so one guesser doesn't pause anyone else.
        for (var i = 0; i < SignInGuard.FailuresPerAddress; i++)
            await SignInAsync(Client(factory, Caddy, forwardedFor: "192.0.2.50"), "wrong-password-" + i);
        var owner = Client(factory, Caddy, forwardedFor: Owner);
        await SignInAsync(owner, Password);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task Forwarded_headers_are_trusted_from_private_networks_only()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        var networks = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value.KnownIPNetworks;

        foreach (var trusted in new[] { "127.0.0.1", "::1", "10.1.2.3", Caddy, "192.168.1.10", "fd12::1" })
            Assert.True(networks.Any(n => n.Contains(IPAddress.Parse(trusted))), trusted);
        foreach (var outside in new[] { Attacker, Owner, "8.8.8.8", "2001:db8::1", "172.32.0.1" })
            Assert.False(networks.Any(n => n.Contains(IPAddress.Parse(outside))), outside);
    }

    [Fact]
    public async Task Changing_the_password_keeps_this_device_and_signs_out_the_others()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        await using var factory = WithPeers(app);
        await CreateOwnerAsync(factory);
        var here = Client(factory, Owner);
        var phone = Client(factory, "192.0.2.80");
        await SignInAsync(here, Password);
        await SignInAsync(phone, Password);

        Assert.Contains("result=wrong", await ChangePasswordAsync(here, "not-my-password", NewPassword, NewPassword), StringComparison.Ordinal);
        Assert.Contains("result=mismatch", await ChangePasswordAsync(here, Password, NewPassword, NewPassword + "x"), StringComparison.Ordinal);
        Assert.Contains("result=short", await ChangePasswordAsync(here, Password, "too-short", "too-short"), StringComparison.Ordinal);
        Assert.Contains("result=changed", await ChangePasswordAsync(here, Password, NewPassword, NewPassword), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await phone.GetAsync("/settings")).StatusCode);

        var later = Client(factory, "192.0.2.90");
        Assert.Contains("That email and password", await SignInAsync(later, Password), StringComparison.Ordinal);
        await SignInAsync(later, NewPassword);
        Assert.Equal(HttpStatusCode.OK, (await later.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task Signing_out_everywhere_ends_every_session_and_leaves_tokens_alone()
    {
        await using var app = new ShortcutsApiTests.AppFactory();
        await using var factory = WithPeers(app);
        await CreateOwnerAsync(factory);
        var token = (await factory.Services.GetRequiredService<LifeHub.Infrastructure.Platform.ApiTokens>().CreateAsync("Test")).PlainText;
        var here = Client(factory, Owner);
        var phone = Client(factory, "192.0.2.80");
        await SignInAsync(here, Password);
        await SignInAsync(phone, Password);

        var page = await here.GetStringAsync("/settings/account");
        var forged = await here.PostAsync(AccountEndpoints.SignOutEverywherePath, Form());
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);

        var response = await here.PostAsync(AccountEndpoints.SignOutEverywherePath, Form(("__RequestVerificationToken", Token(page, AccountEndpoints.PasswordPath))));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/login", response.Headers.Location!.OriginalString, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.Redirect, (await here.GetAsync("/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await phone.GetAsync("/settings")).StatusCode);

        var shortcut = Client(factory, "192.0.2.70");
        shortcut.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await shortcut.GetAsync("/api/v1/reminders")).StatusCode);

        await SignInAsync(here, Password);
        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task The_demo_keeps_its_shared_password()
    {
        await using var demo = new ShortcutsApiTests.AppFactory(demo: true);
        await using var factory = WithPeers(demo);
        var client = Client(factory, Owner);
        await SignInAsync(client, LifeHub.Web.Components.Shared.DemoAccount.Password, LifeHub.Web.Components.Shared.DemoAccount.Email);

        var page = await client.GetStringAsync("/settings/account");
        Assert.DoesNotContain($"action=\"{AccountEndpoints.PasswordPath}\"", page, StringComparison.Ordinal);
        var token = Token(await client.GetStringAsync("/settings"), "/account/logout");
        var response = await client.PostAsync(AccountEndpoints.PasswordPath, Form(("__RequestVerificationToken", token),
            ("current", LifeHub.Web.Components.Shared.DemoAccount.Password), ("new", NewPassword), ("confirm", NewPassword)));
        Assert.Contains("result=demo", response.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(LifeHub.Web.Components.Shared.DemoAccount.Email);
        Assert.True(await users.CheckPasswordAsync(user!, LifeHub.Web.Components.Shared.DemoAccount.Password));
    }

    /// <summary>
    /// The test server has no client address, so a test header stands in for the connection's
    /// address (before the forwarded-headers step), and sessions are checked on every request.
    /// </summary>
    private static WebApplicationFactory<Program> WithPeers(WebApplicationFactory<Program> app) =>
        app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, PeerAddress>();
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
        }));

    private static HttpClient Client(WebApplicationFactory<Program> factory, string peer, string? forwardedFor = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(PeerAddress.Header, peer);
        if (forwardedFor is not null) client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        return client;
    }

    private static async Task CreateOwnerAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var created = await users.CreateAsync(new IdentityUser { UserName = Email, Email = Email }, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
    }

    /// <summary>Posts the sign-in form; returns the page shown when sign-in didn't go through.</summary>
    private static async Task<string> SignInAsync(HttpClient client, string password, string email = Email)
    {
        var login = await client.GetStringAsync("/account/login");
        var response = await client.PostAsync("/account/login", Form(
            ("_handler", "login"),
            ("__RequestVerificationToken", Token(login, null)),
            ("Input.Email", email),
            ("Input.Password", password),
            ("Input.RememberMe", "false")));
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK, response.StatusCode.ToString());
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Posts Settings › Account's password form; returns where it sent the browser.</summary>
    private static async Task<string> ChangePasswordAsync(HttpClient client, string current, string next, string confirm)
    {
        var page = await client.GetStringAsync("/settings/account");
        var response = await client.PostAsync(AccountEndpoints.PasswordPath, Form(
            ("__RequestVerificationToken", Token(page, AccountEndpoints.PasswordPath)),
            ("current", current), ("new", next), ("confirm", confirm)));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] fields) =>
        new(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));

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

    private sealed class PeerAddress : IStartupFilter
    {
        public const string Header = "X-Test-Peer";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate nextStep) =>
            {
                if (context.Request.Headers.TryGetValue(Header, out var peer))
                    context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                return nextStep(context);
            });
            next(app);
        };
    }
}
