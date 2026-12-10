using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Export;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.MediaVault;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

/// <summary>Lending records out and getting them back (decision 049).</summary>
public sealed class LoanTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly LibraryWriter _writer;
    private readonly LoanService _loans;

    public LoanTests()
    {
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _loans = new LoanService(_db, _clock);
    }

    public void Dispose() => _db.Dispose();

    private async Task<int> CopyAsync(string title, string id) => (await _writer.AddCopyAsync(Build.Details(title, sourceId: id), new CopyDraft())).CopyId;

    // ---------- storing ----------

    [Fact]
    public async Task A_copy_can_be_out_on_one_loan_at_a_time()
    {
        var copy = await CopyAsync("Salt & Static", "1");
        var loan = await _loans.LendAsync(copy, "  Dana  ", Today.AddDays(-3), Today.AddDays(27), "with the poster");

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => _loans.LendAsync(copy, "Sam", Today, null));
        Assert.Contains("already lent out", again.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentException>(() => _loans.LendAsync(copy, "   ", Today, null));

        var (outNow, back) = await _loans.ListAsync();
        var v = Assert.Single(outNow);
        Assert.Equal((loan, "Dana", "Salt & Static", 3, false), (v.LoanId, v.Borrower, v.Title, v.DaysOut, v.Overdue));
        Assert.Empty(back);
    }

    [Fact]
    public async Task The_back_by_day_cannot_come_before_the_loan()
    {
        var copy = await CopyAsync("Salt & Static", "1");
        await Assert.ThrowsAsync<ArgumentException>(() => _loans.LendAsync(copy, "Dana", Today, Today.AddDays(-1)));
    }

    [Fact]
    public async Task Returning_keeps_the_loan_as_history_and_frees_the_copy()
    {
        var copy = await CopyAsync("Salt & Static", "1");
        var loan = await _loans.LendAsync(copy, "Dana", Today.AddDays(-10), null);
        await _loans.ReturnAsync(loan);

        var (outNow, back) = await _loans.ListAsync();
        Assert.Empty(outNow);
        var v = Assert.Single(back);
        Assert.Equal(Today, v.ReturnedOn);
        Assert.Equal(10, v.DaysOut);

        await _loans.LendAsync(copy, "Sam", Today, null);
        Assert.Single((await _loans.ListAsync()).Out);
    }

    [Fact]
    public async Task Another_month_runs_from_the_later_of_today_and_the_back_by_day()
    {
        var copy = await CopyAsync("Salt & Static", "1");
        var late = await _loans.LendAsync(copy, "Dana", Today.AddDays(-60), Today.AddDays(-30));
        Assert.True(Assert.Single(await _loans.OutAsync()).Overdue);

        await _loans.ExtendAsync(late, 30);
        var v = Assert.Single(await _loans.OutAsync());
        Assert.Equal(Today.AddDays(30), v.DueBack);
        Assert.False(v.Overdue);

        await _loans.ExtendAsync(late, 30);
        Assert.Equal(Today.AddDays(60), Assert.Single(await _loans.OutAsync()).DueBack);
    }

    [Fact]
    public async Task Removing_the_copy_removes_its_loans_and_a_mistake_can_be_undone()
    {
        var a = await CopyAsync("Salt & Static", "1");
        var b = await CopyAsync("Night Ferry", "2");
        var mistake = await _loans.LendAsync(a, "Dana", Today, null);
        await _loans.LendAsync(b, "Sam", Today, null);

        await _loans.DeleteAsync(mistake);
        await new LibraryEditor(_db, new InMemoryStorage(), _clock).DeleteCopyAsync(b);

        await using var db = _db.CreateDbContext();
        Assert.Equal(0, await db.CopyLoans.CountAsync());
    }

    [Fact]
    public async Task Suggestions_put_people_first_then_past_borrowers_not_already_listed()
    {
        await using (var db = _db.CreateDbContext())
        {
            db.Connections.Add(new LifeHub.Core.LifeOs.Connection { Name = "Dana Lee" });
            db.Connections.Add(new LifeHub.Core.LifeOs.Connection { Name = "Old pal", Archived = true });
            await db.SaveChangesAsync();
        }
        var copy = await CopyAsync("Salt & Static", "1");
        await _loans.ReturnAsync(await _loans.LendAsync(copy, "Dana", Today.AddDays(-9), null));
        await _loans.ReturnAsync(await _loans.LendAsync(copy, "Alex", Today.AddDays(-5), null));

        Assert.Equal(["Dana Lee", "Alex"], await _loans.BorrowerSuggestionsAsync());
    }

    [Fact]
    public async Task The_library_and_the_export_carry_loans()
    {
        var copy = await CopyAsync("Salt & Static", "1");
        await _loans.LendAsync(copy, "Dana", Today.AddDays(-3), null);

        var lib = await new LibraryQueries(_db).LoadAsync();
        Assert.Equal("Dana", lib.Copies.Single().CurrentLoan!.Borrower);
        Assert.Equal("Dana", ShelfMap.Build(lib.Releases).Single().Entries.Single().LentTo);

        var json = CollectionJson.Write(await new LibraryQueries(_db).LoadForExportAsync(), new HashSet<int>(), _clock.Now);
        Assert.Contains("\"borrower\": \"Dana\"", json, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- rules ----------

    private static LoanView View(string title, string who, int lentAgo, int? dueIn, int? backAgo = null) =>
        new(1, 1, "g", title, "Artist", who, Today.AddDays(-lentAgo), dueIn is { } d ? Today.AddDays(d) : null,
            backAgo is { } b ? Today.AddDays(-b) : null, lentAgo - (backAgo ?? 0), backAgo is null && dueIn is < 0);

    [Fact]
    public void Status_lines_read_plainly()
    {
        Assert.Equal("Since Dec 1", Loans.Status(View("A", "Dana", 8, null), Today));
        Assert.Equal("Since Dec 1, back by Jan 8, 2027", Loans.Status(View("A", "Dana", 8, 30), Today));
        Assert.Equal("Since Dec 1, back by today", Loans.Status(View("A", "Dana", 8, 0), Today));
        Assert.Equal("Since Oct 10, was due back Dec 6", Loans.Status(View("A", "Dana", 60, -3), Today));
        Assert.Equal("Lent Oct 10, back Nov 29", Loans.Status(View("A", "Dana", 60, null, 10), Today));
    }

    [Fact]
    public void A_first_name_counts_toward_a_person()
    {
        var out1 = new[] { View("A", "Dana", 3, null), View("B", "dana lee", 3, null), View("C", "Sam", 3, null) };
        Assert.Equal(2, Loans.HeldBy(out1, "Dana Lee"));
        Assert.Equal(0, Loans.HeldBy(out1, "Priya"));
    }

    // ---------- the bell, Ask and the digest ----------

    [Fact]
    public void The_bell_rings_only_for_loans_past_their_back_by_day()
    {
        Assert.Empty(LoanNotificationSource.Build([View("A", "Dana", 3, 10), View("B", "Sam", 90, null)]));

        var one = Assert.Single(LoanNotificationSource.Build([View("Blue Hour", "Dana", 40, -2), View("B", "Sam", 3, 10)]));
        Assert.Equal("Ask Dana for Blue Hour back", one.Title);
        Assert.Equal("Lent 40 days ago.", one.Detail);
        Assert.Equal("/media/loans", one.Href);

        var many = Assert.Single(LoanNotificationSource.Build([View("A", "Dana", 40, -2), View("B", "Dana", 50, -9)]));
        Assert.Equal(("2 records to get back", "All with Dana."), (many.Title, many.Detail));
    }

    private static readonly AskContext Context = new(Today, ["Groceries"], ["Mira Okafor"], [], []);

    [Theory]
    [InlineData("Who has my records?")]
    [InlineData("what have I lent out")]
    [InlineData("who borrowed my copy of Blue Hour")]
    [InlineData("anything on loan?")]
    public void Loan_questions_are_recognised(string q) => Assert.Equal(AskTool.Loans, AskRules.Parse(q, Context).Tool);

    [Fact]
    public void Money_loans_are_not_record_loans()
    {
        Assert.NotEqual(AskTool.Loans, AskRules.Parse("how much did I spend on groceries", Context).Tool);
        Assert.NotEqual(AskTool.Loans, AskRules.Parse("I borrowed money from Sam", Context).Tool);
        Assert.Equal(AskTool.Loans, OllamaInterpreter.Read("""{"tool":"loans","period":"none","compare":false}""", Context)!.Tool);
    }

    [Fact]
    public void Ask_says_who_has_what()
    {
        var data = new AskData(Today, Today.ToDateTime(new TimeOnly(15, 0)), TimeZoneInfo.Utc);
        Assert.Equal("Nothing is lent out. Every record is home.", AskAnswers.Loans(data).Text);

        var one = AskAnswers.Loans(data with { Loans = [View("Blue Hour", "Dana", 8, null)] });
        Assert.Equal("Dana has Blue Hour, since Dec 1.", one.Text);

        var many = AskAnswers.Loans(data with { Loans = [View("A", "Dana", 40, -2), View("B", "Sam", 3, 10), View("C", "Dana", 3, null)] });
        Assert.Equal("3 records are lent out, to Dana and Sam. 1 is past its back-by day.", many.Text);
        Assert.Equal("A: Dana. Since Oct 30, was due back Dec 7", many.Details[0]);
    }

    [Fact]
    public void The_digest_asks_for_late_records_back()
    {
        var data = new AskData(Today, Today.ToDateTime(new TimeOnly(18, 0)), TimeZoneInfo.Utc, null, [], [], []);
        Assert.Contains("Ask Dana for Blue Hour back.", WeeklyDigest.Write(data with { Loans = [View("Blue Hour", "Dana", 40, -2), View("B", "Sam", 3, 10)] }).Lines);
        Assert.Contains("2 lent records are past their back-by day.", WeeklyDigest.Write(data with { Loans = [View("A", "Dana", 40, -2), View("B", "Sam", 30, -1)] }).Lines);
        Assert.DoesNotContain(WeeklyDigest.Write(data with { Loans = [View("B", "Sam", 3, 10)] }).Lines, l => l.Contains("back", StringComparison.Ordinal) && l.Contains("Sam", StringComparison.Ordinal));
    }
}
