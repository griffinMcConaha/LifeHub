using System.Net;
using System.Text.RegularExpressions;
using LifeHub.Core.Finance;
using LifeHub.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LifeHub.Tests.Web;

public sealed partial class WebSecurityTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Finance_keeps_the_reporting_month_and_budget_measure_consistent(bool knownMonth)
    {
        var december = new DateOnly(2026, 12, 1);
        var january = new DateOnly(2027, 1, 1);
        var snapshot = FinanceSnapshot.Empty("Test budget", DateTimeOffset.UtcNow) with
        {
            DashboardMonth = knownMonth ? december : null,
            Figures = [new("Spent so far", "$1,200", "$200 over plan"), new("Left to spend", "($450)", "Month complete")],
            Transactions = [
                new(5, december, "December purchase", 1200, "Expense", "Food", "Checking", null, false, true, december, 1200, "Essentials", null),
                new(6, january, "January purchase", 25, "Expense", "Food", "Checking", null, false, true, january, 25, "Essentials", null)]
        };
        await using var parent = new ShortcutsApiTests.AppFactory(demo: true);
        await using var app = parent.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFinanceSource>(); services.AddSingleton<IFinanceSource>(new DashboardSource(snapshot));
            services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(new FixedClock(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
        }));
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var login = await client.GetStringAsync("/account/login");
        await client.PostAsync("/account/login", new FormUrlEncodedContent([
            new("_handler", "login"), new("__RequestVerificationToken", Token(login, null)),
            new("Input.Email", "demo@lifehub.example"), new("Input.Password", "vinyl-demo-2026"), new("Input.RememberMe", "false")]));
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/finance"));
        var hero = Regex.Match(html, "<header class=\"fin-hero\".*?</header>", RegexOptions.Singleline).Value;
        Assert.NotEmpty(hero);
        if (knownMonth)
        {
            Assert.Contains("December 2026", hero, StringComparison.Ordinal);
            Assert.Contains("complete", hero, StringComparison.Ordinal);
            Assert.Contains("$200", hero, StringComparison.Ordinal);
            Assert.Contains("Separate discretionary budget", hero, StringComparison.Ordinal);
            Assert.DoesNotContain("fin-pace-mark", hero, StringComparison.Ordinal);
            Assert.Contains("month=2026-12", html, StringComparison.Ordinal);
            Assert.DoesNotContain("January 2027 by category", html, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("January 2027", hero, StringComparison.Ordinal);
            Assert.Contains("$25", hero, StringComparison.Ordinal);
            Assert.Contains("reporting month is unavailable", hero, StringComparison.Ordinal);
            Assert.DoesNotContain("$1,200", hero, StringComparison.Ordinal);
            Assert.DoesNotContain("Separate discretionary budget", hero, StringComparison.Ordinal);
            Assert.DoesNotContain("fin-pace-mark", hero, StringComparison.Ordinal);
        }
    }

    private sealed class DashboardSource(FinanceSnapshot snapshot) : IFinanceSource
    {
        public string Name => "Test budget";
        public bool IsSample => false;
        public bool CanWrite => false;
        public Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(snapshot);
        public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken) => Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "Read only"));
        public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken) => Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "Read only"));
    }
}
