using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Tests.Web;

/// <summary>
/// The whole app with a real (not sample) budget sheet configured and Google misbehaving: pages
/// still answer quickly, and a bad key never stops LifeHub from starting.
/// </summary>
public sealed partial class GoogleFailureTests
{
    private const string Email = "owner@example.com";
    private const string Password = "a-long-test-password";

    /// <summary>Google that never answers.</summary>
    private sealed class HangingGoogle : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    private sealed class SheetFactory(string? keyJson, string? keyFile = null, bool hang = false) : WebApplicationFactory<Program>
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "lifehub-google-" + Guid.NewGuid().ToString("N"));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Directory.CreateDirectory(_root);
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:LifeHub", $"Data Source={Path.Combine(_root, "test.db")};Pooling=False");
            builder.UseSetting("LifeHub:Database", "Sqlite");
            builder.UseSetting("LifeHub:StoragePath", Path.Combine(_root, "storage"));
            builder.UseSetting("LifeHub:Demo", "false");
            builder.UseSetting("LifeHub:ExternalClients", "Fake");
            builder.UseSetting("Finance:SpreadsheetId", "sheet-123");
            builder.UseSetting("Finance:ReadTimeout", "00:00:02");
            builder.UseSetting("GoogleCalendar:CalendarId", "cal@group.calendar.google.com");
            if (keyJson is not null) builder.UseSetting("Finance:ServiceAccountJson", keyJson);
            if (keyFile is not null) builder.UseSetting("Finance:ServiceAccountKeyFile", keyFile);
            if (hang)
            {
                builder.ConfigureTestServices(services =>
                    services.AddHttpClient("google-sheets").ConfigurePrimaryHttpMessageHandler(() => new HangingGoogle()));
            }
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        }
    }

    private static string ValidKey()
    {
        using var rsa = RSA.Create(2048);
        return JsonSerializer.Serialize(new { client_email = "lifehub@example-project.iam.gserviceaccount.com", private_key = rsa.ExportPkcs8PrivateKeyPem() });
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("{\"client_email\":\"a@b.c\"}")]
    [InlineData("{\"client_email\":\"a@b.c\",\"private_key\":\"-----BEGIN PRIVATE KEY-----\\nnot a key\\n-----END PRIVATE KEY-----\"}")]
    public async Task A_bad_google_key_does_not_stop_the_app_and_finance_says_why(string keyJson)
    {
        await using var app = new SheetFactory(keyJson);
        var client = await SignedInClientAsync(app);

        var finance = await client.GetAsync("/finance");
        Assert.Equal(HttpStatusCode.OK, finance.StatusCode);
        var html = await finance.Content.ReadAsStringAsync();
        Assert.Contains("service-account key", html, StringComparison.Ordinal);
        Assert.DoesNotContain("$0", html, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/calendar")).StatusCode);
    }

    [Fact]
    public async Task A_missing_key_file_does_not_stop_the_app()
    {
        await using var app = new SheetFactory(keyJson: null, keyFile: "/nowhere/lifehub-key.json");
        var client = await SignedInClientAsync(app);
        var html = await client.GetStringAsync("/finance");
        Assert.Contains("service-account key", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_google_hangs_pages_answer_within_seconds_and_show_no_figures()
    {
        await using var app = new SheetFactory(ValidKey(), hang: true);
        var client = await SignedInClientAsync(app);

        foreach (var page in new[] { "/finance", "/", "/calendar", "/finance/spending", "/finance/cashflow", "/finance/recurring", "/finance/transactions" })
        {
            var timer = Stopwatch.StartNew();
            var response = await client.GetAsync(page);
            timer.Stop();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{page}: {response.StatusCode}");
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10), $"{page} took {timer.Elapsed.TotalSeconds:0.0} s");
            if (page.StartsWith("/finance", StringComparison.Ordinal))
            {
                var html = await response.Content.ReadAsStringAsync();
                Assert.Contains("page-problem", html, StringComparison.Ordinal);
                Assert.DoesNotContain("$0", html, StringComparison.Ordinal);
                Assert.DoesNotContain("Inbox zero", html, StringComparison.Ordinal);
            }
        }
    }

    private static async Task<HttpClient> SignedInClientAsync(SheetFactory app)
    {
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var created = await users.CreateAsync(new IdentityUser { UserName = Email, Email = Email }, Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var login = await client.GetStringAsync("/account/login");
        var token = TokenInput().Match(login);
        Assert.True(token.Success, "No antiforgery token in the page");
        var response = await client.PostAsync("/account/login", new FormUrlEncodedContent(
        [
            new("_handler", "login"),
            new("__RequestVerificationToken", WebUtility.HtmlDecode(token.Groups[1].Value)),
            new("Input.Email", Email),
            new("Input.Password", Password),
            new("Input.RememberMe", "false"),
        ]));
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK, response.StatusCode.ToString());
        return client;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" (?:type=\"hidden\" )?value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();
}
