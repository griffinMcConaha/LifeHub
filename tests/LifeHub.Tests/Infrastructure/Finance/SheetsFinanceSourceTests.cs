using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeHub.Core.Finance;
using LifeHub.Infrastructure.Finance;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.Finance;

/// <summary>The Google Sheets source against a fake Google: sign-in, reads, and every write guard.</summary>
public sealed class SheetsFinanceSourceTests
{
    private const string SheetId = "sheet-123";

    /// <summary>A pretend Google: a token endpoint and a workbook made of the sample grids.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public Dictionary<string, List<List<string>>> Tabs { get; } = SampleBudgetWorkbook.Tabs.ToDictionary(
            t => t.Key, t => t.Value.Select(r => r.ToList()).ToList());
        public HashSet<string> FormulaCells { get; } = [];
        public List<(string Method, string Url, string? Body)> Calls { get; } = [];
        public int TokenRequests { get; private set; }
        public HttpStatusCode SheetStatus { get; set; } = HttpStatusCode.OK;
        public bool Hang { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.ToString());
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request.Method.Method, url, body));
            if (Hang) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (url.StartsWith(GoogleSheetsClient.DefaultTokenUri, StringComparison.Ordinal))
            {
                TokenRequests++;
                return Json(new { access_token = "token-" + TokenRequests, expires_in = 3600 });
            }
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            if (SheetStatus != HttpStatusCode.OK) return new HttpResponseMessage(SheetStatus);

            if (url.Contains("values:batchGet", StringComparison.Ordinal))
            {
                var ranges = request.RequestUri.Query.TrimStart('?').Split('&')
                    .Where(p => p.StartsWith("ranges=", StringComparison.Ordinal))
                    .Select(p => Uri.UnescapeDataString(p["ranges=".Length..]));
                // Like Google: a range on a tab that doesn't exist fails the whole batch.
                if (ranges.Any(r => !Tabs.ContainsKey(Tab(r)))) return new HttpResponseMessage(HttpStatusCode.BadRequest);
                return Json(new { valueRanges = ranges.Select(r => new { range = r, values = Tabs[Tab(r)] }) });
            }
            var range = url.Split("/values/")[1].Split('?')[0];
            if (request.Method == HttpMethod.Put)
            {
                var value = JsonDocument.Parse(body!).RootElement.GetProperty("values")[0][0];
                Set(range, value.ValueKind == JsonValueKind.True ? "TRUE" : value.GetString()!);
                return Json(new { });
            }
            var formulas = url.Contains("valueRenderOption=FORMULA", StringComparison.Ordinal);
            if (range.Contains(':', StringComparison.Ordinal))
            {
                var (cells, column) = Locate(range[..range.IndexOf(':', StringComparison.Ordinal)]);
                return Json(new { range, values = new[] { cells.Skip(column).ToArray() } });
            }
            var cell = Get(range);
            if (formulas && FormulaCells.Contains(range)) cell = "=VLOOKUP(B5,Rules!A:D,4,FALSE)";
            return Json(new { range, values = new[] { new[] { cell } } });
        }

        private static string Tab(string range) => range[..range.LastIndexOf('!')].Trim('\'');

        private (List<string> Row, int Col) Locate(string range)
        {
            var a1 = range[(range.LastIndexOf('!') + 1)..];
            var letters = new string(a1.TakeWhile(char.IsLetter).ToArray());
            var row = int.Parse(a1[letters.Length..], System.Globalization.CultureInfo.InvariantCulture);
            var col = letters.Aggregate(0, (n, c) => n * 26 + (c - 'A' + 1)) - 1;
            var grid = Tabs[Tab(range)];
            while (grid.Count < row) grid.Add([]);
            var cells = grid[row - 1];
            while (cells.Count <= col) cells.Add("");
            return (cells, col);
        }

        private string Get(string range) { var (r, c) = Locate(range); return r[c]; }
        private void Set(string range, string value) { var (r, c) = Locate(range); r[c] = value; }

        private static HttpResponseMessage Json(object value) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    }

    private static ServiceAccountKey Key()
    {
        using var rsa = RSA.Create(2048);
        return new ServiceAccountKey("lifehub@example-project.iam.gserviceaccount.com", rsa.ExportPkcs8PrivateKeyPem(), null);
    }

    private static (SheetsFinanceSource Source, FakeGoogle Google, FixedClock Clock) Create(bool allowWrites = true)
    {
        var google = new FakeGoogle();
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var client = new GoogleSheetsClient(new HttpClient(google), Key(), clock);
        var options = new FinanceOptions { SpreadsheetId = SheetId, ServiceAccountJson = "{}", AllowWrites = allowWrites, DisplayName = "Budget" };
        return (new SheetsFinanceSource(client, options, clock, NullLogger<SheetsFinanceSource>.Instance), google, clock);
    }

    [Fact]
    public async Task A_recurring_account_is_read_from_its_own_table_and_protects_the_stop_write()
    {
        var (source, google, _) = Create();
        var grid = google.Tabs["Accounts & Goals"];
        grid[8].Add("Account");
        grid[9].Add("Checking");
        var charge = (await source.ReadAsync(default)).RecurringCharges.Single(r => r.Name == "Music streaming");
        Assert.Equal("Checking", charge.Account);
        grid[9][^1] = "Other checking";
        Assert.Equal(WriteOutcome.RowChanged, (await source.StopRecurringAsync(charge, default)).Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stopping_a_projected_card_bill_checks_its_raw_amount_and_writes_only_status(bool changed)
    {
        var (source, google, _) = Create();
        var grid = google.Tabs["Recurring Bills"];
        var header = grid.FindIndex(r => r.Contains("Name") && r.Contains("Paid"));
        var columns = grid[header];
        var cells = Enumerable.Repeat("", columns.Count).ToList();
        cells[columns.IndexOf("Name")] = "Sample card";
        cells[columns.IndexOf("Amount")] = "$25.00";
        cells[columns.IndexOf("Due date")] = "1/15/2027";
        cells[columns.IndexOf("Type")] = "Minimum payment";
        cells[columns.IndexOf("Status")] = "Active";
        grid.Insert(header + 1, cells);
        var snapshot = await source.ReadAsync(default);
        var original = snapshot.Bills.Single(b => b.Name == "Sample card");
        var bill = Assert.Single(BudgetSheet.CardBillsAtFullAmount([original], [], [("Sample card statement", 300m)]));
        Assert.Equal(300m, bill.Amount);
        if (changed) cells[columns.IndexOf("Amount")] = "$26.00";
        var result = await source.StopBillAsync(bill, default);
        Assert.Equal(changed ? WriteOutcome.RowChanged : WriteOutcome.Written, result.Outcome);
        Assert.Equal(changed ? "$26.00" : "$25.00", cells[columns.IndexOf("Amount")]);
        Assert.Equal(changed ? "Active" : "Inactive", cells[columns.IndexOf("Status")]);
        Assert.Equal(changed ? 0 : 1, google.Calls.Count(c => c.Method == "PUT"));
    }

    [Fact]
    public async Task Reads_every_tab_in_one_call_and_reuses_the_token()
    {
        var (source, google, clock) = Create();
        var snapshot = await source.ReadAsync(default);
        Assert.Equal(7, snapshot.Transactions.Count);
        Assert.Equal(5, snapshot.Accounts.Count);
        Assert.Empty(snapshot.Problems);
        // The budget tabs in one call; the optional Dashboard tab (decision 080) in a second, so a sheet without one still loads.
        Assert.Single(google.Calls, c => c.Url.Contains("batchGet", StringComparison.Ordinal) && c.Url.Contains("Transactions", StringComparison.Ordinal));
        Assert.Single(google.Calls, c => c.Url.Contains("batchGet", StringComparison.Ordinal) && c.Url.Contains("Dashboard", StringComparison.Ordinal));

        await source.ReadAsync(default);
        Assert.Equal(1, google.TokenRequests);
        clock.Now = clock.Now.AddMinutes(59.5);
        await source.ReadAsync(default);
        Assert.Equal(2, google.TokenRequests); // renewed before it expires
    }

    [Fact]
    public void The_signed_assertion_is_a_valid_rs256_jwt_for_the_sheets_scope()
    {
        using var rsa = RSA.Create(2048);
        var key = new ServiceAccountKey("svc@example.iam.gserviceaccount.com", rsa.ExportPkcs8PrivateKeyPem(), null);
        var client = new GoogleSheetsClient(new HttpClient(), key, TimeProvider.System);
        var parts = client.SignedAssertion(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero)).Split('.');
        static byte[] B64(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
        var claims = JsonDocument.Parse(B64(parts[1])).RootElement;
        Assert.Equal("svc@example.iam.gserviceaccount.com", claims.GetProperty("iss").GetString());
        Assert.Equal("https://www.googleapis.com/auth/spreadsheets", claims.GetProperty("scope").GetString());
        Assert.Equal(3600, claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64());
        Assert.True(rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), B64(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public async Task Categorizing_writes_category_and_need_want_to_that_row_only()
    {
        var (source, google, _) = Create();
        var steam = (await source.ReadAsync(default)).Transactions.Single(t => t.Description == "STEAM PURCHASE");
        var result = await source.CategorizeAsync(steam, "Video games", "Want", default);
        Assert.True(result.Ok, result.Message);

        var puts = google.Calls.Where(c => c.Method == "PUT").Select(c => c.Url).ToList();
        Assert.Equal(2, puts.Count);
        Assert.Contains(puts, u => u.Contains("'Transactions'!E8?", StringComparison.Ordinal) && u.Contains("USER_ENTERED", StringComparison.Ordinal));
        Assert.Contains(puts, u => u.Contains("'Transactions'!G8?", StringComparison.Ordinal));

        var after = (await source.ReadAsync(default)).Transactions.Single(t => t.SheetRow == steam.SheetRow);
        Assert.Equal("Video games", after.Category);
        Assert.Equal("Want", after.NeedWant);
    }

    [Fact]
    public async Task A_typed_uncategorized_section_takes_the_section_the_category_already_uses()
    {
        var (source, google, _) = Create();
        var sunoco = (await source.ReadAsync(default)).Transactions.Single(t => t.Description == "Sunoco 2231");
        var result = await source.CategorizeAsync(sunoco, "Gas", "Need", default);
        Assert.True(result.Ok, result.Message);

        var puts = google.Calls.Where(c => c.Method == "PUT").Select(c => c.Url).ToList();
        Assert.Equal(3, puts.Count);
        Assert.Contains(puts, u => u.Contains($"'Transactions'!M{sunoco.SheetRow}?", StringComparison.Ordinal));
        var after = (await source.ReadAsync(default)).Transactions.Single(t => t.SheetRow == sunoco.SheetRow);
        Assert.Equal("Essentials", after.BudgetSection);
        Assert.False(after.NeedsCategory);
    }

    [Fact]
    public async Task A_row_that_moved_since_it_was_shown_is_not_written()
    {
        var (source, google, _) = Create();
        var steam = (await source.ReadAsync(default)).Transactions.Single(t => t.Description == "STEAM PURCHASE");
        google.Tabs["Transactions"][steam.SheetRow - 1][1] = "Something else entirely"; // a sort moved another row here
        var result = await source.CategorizeAsync(steam, "Video games", null, default);
        Assert.Equal(WriteOutcome.RowChanged, result.Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task A_formula_cell_is_never_overwritten()
    {
        var (source, google, _) = Create();
        var steam = (await source.ReadAsync(default)).Transactions.Single(t => t.Description == "STEAM PURCHASE");
        google.FormulaCells.Add($"'Transactions'!E{steam.SheetRow}");
        var result = await source.CategorizeAsync(steam, "Video games", null, default);
        Assert.Equal(WriteOutcome.FormulaCell, result.Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task Read_only_mode_writes_nothing()
    {
        var (source, google, _) = Create(allowWrites: false);
        var snapshot = await source.ReadAsync(default);
        Assert.Equal(WriteOutcome.ReadOnly, (await source.CategorizeAsync(snapshot.Transactions[3], "X", null, default)).Outcome);
        Assert.Equal(WriteOutcome.ReadOnly, (await source.MarkBillPaidAsync(snapshot.Bills[0], default)).Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task Marking_a_bill_paid_ticks_its_paid_cell()
    {
        var (source, google, _) = Create();
        var loan = (await source.ReadAsync(default)).Bills.Single(b => b.Name == "Student loan");
        var result = await source.MarkBillPaidAsync(loan, default);
        Assert.True(result.Ok, result.Message);
        Assert.Contains(google.Calls, c => c.Method == "PUT" && c.Url.Contains("'Recurring Bills'!G9?", StringComparison.Ordinal) && c.Body!.Contains("true", StringComparison.Ordinal));
        Assert.True((await source.ReadAsync(default)).Bills.Single(b => b.Name == "Student loan").Paid);
    }

    [Theory]
    [InlineData(0, "A different bill")]
    [InlineData(1, "$99.00")]
    [InlineData(2, "1/11/2027")]
    public async Task A_changed_bill_occurrence_is_not_marked_paid(int column, string replacement)
    {
        var (source, google, _) = Create();
        var bill = (await source.ReadAsync(default)).Bills.Single(b => b.Name == "Student loan");
        google.Tabs["Recurring Bills"][bill.SheetRow - 1][column] = replacement;
        var result = await source.MarkBillPaidAsync(bill, default);
        Assert.Equal(WriteOutcome.RowChanged, result.Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task A_reordered_category_column_cannot_receive_a_stale_write()
    {
        var (source, google, _) = Create();
        var row = (await source.ReadAsync(default)).Transactions.Single(t => t.Description == "STEAM PURCHASE");
        google.Tabs["Transactions"][3][4] = "Need / Want";
        var result = await source.CategorizeAsync(row, "Video games", "Want", default);
        Assert.Equal(WriteOutcome.RowChanged, result.Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task Stopping_a_recurring_charge_updates_only_status_and_keeps_the_row()
    {
        var (source, google, _) = Create();
        var snapshot = await source.ReadAsync(default);
        var charge = snapshot.RecurringCharges.Single(r => r.Name == "Music streaming");
        Assert.NotNull(charge.StatusColumn);
        var result = await source.StopRecurringAsync(charge, default);
        Assert.True(result.Ok, result.Message);
        var after = await source.ReadAsync(default);
        Assert.Equal("Inactive", after.RecurringCharges.Single(r => r.Name == charge.Name).Status);
        Assert.Equal(snapshot.RecurringCharges.Count, after.RecurringCharges.Count);
        Assert.Single(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task Stopping_a_bill_does_not_mark_it_paid_or_delete_history()
    {
        var (source, google, _) = Create();
        var snapshot = await source.ReadAsync(default);
        var bill = snapshot.Bills.Single(b => b.Name == "Student loan");
        Assert.True((await source.StopBillAsync(bill, default)).Ok);
        var after = await source.ReadAsync(default);
        var stopped = after.Bills.Single(b => b.Name == bill.Name);
        Assert.Equal("Inactive", stopped.Status); Assert.False(stopped.Paid);
        Assert.Equal(bill.DueDate, stopped.DueDate); Assert.Equal(snapshot.Bills.Count, after.Bills.Count);
        Assert.Single(google.Calls, c => c.Method == "PUT");
    }

    [Fact]
    public async Task Stopping_protects_formulas_moved_rows_and_read_only_sources()
    {
        var (source, google, _) = Create();
        var snapshot = await source.ReadAsync(default);
        var charge = snapshot.RecurringCharges.Single(r => r.Name == "Music streaming");
        google.FormulaCells.Add($"'Accounts & Goals'!{charge.StatusColumn}{charge.SheetRow}");
        Assert.Equal(WriteOutcome.FormulaCell, (await source.StopRecurringAsync(charge, default)).Outcome);
        google.FormulaCells.Clear();
        google.Tabs["Accounts & Goals"][charge.SheetRow - 1][9] = "$99.00";
        Assert.Equal(WriteOutcome.RowChanged, (await source.StopRecurringAsync(charge, default)).Outcome);
        Assert.DoesNotContain(google.Calls, c => c.Method == "PUT");
        var (readOnly, _, _) = Create(false);
        Assert.Equal(WriteOutcome.ReadOnly, (await readOnly.StopRecurringAsync(charge, default)).Outcome);
        Assert.Equal(WriteOutcome.ReadOnly, (await readOnly.StopBillAsync(snapshot.Bills[0], default)).Outcome);
    }

    [Fact]
    public async Task Access_refused_shows_how_to_share_the_sheet_and_no_numbers()
    {
        var (source, google, _) = Create();
        google.SheetStatus = HttpStatusCode.Forbidden;
        var snapshot = await source.ReadAsync(default);
        Assert.Empty(snapshot.Transactions);
        var problem = Assert.Single(snapshot.Problems);
        Assert.Contains("lifehub@example-project.iam.gserviceaccount.com", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("'Recurring Bills'!A1:P400", "Recurring Bills")]
    [InlineData("Transactions!A1:Z5000", "Transactions")]
    [InlineData("'Griffin''s tab'!A1", "Griffin's tab")]
    public void Tab_names_are_unquoted(string range, string tab) => Assert.Equal(tab, GoogleSheetsClient.TabName(range));

    [Fact]
    public async Task A_stuck_google_gives_up_at_the_read_timeout_with_a_problem_and_no_figures()
    {
        var google = new FakeGoogle { Hang = true };
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var options = new FinanceOptions { SpreadsheetId = SheetId, ServiceAccountJson = "{}", ReadTimeout = TimeSpan.FromMilliseconds(300) };
        var source = new SheetsFinanceSource(new GoogleSheetsClient(new HttpClient(google), Key(), clock), options, clock, NullLogger<SheetsFinanceSource>.Instance);

        var timer = System.Diagnostics.Stopwatch.StartNew();
        var snapshot = await source.ReadAsync(default);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5), timer.Elapsed.ToString());
        Assert.True(snapshot.Failed);
        Assert.Single(snapshot.Problems);
    }

    [Fact]
    public async Task A_page_that_goes_away_still_cancels_the_read()
    {
        var google = new FakeGoogle { Hang = true };
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var options = new FinanceOptions { SpreadsheetId = SheetId, ServiceAccountJson = "{}", ReadTimeout = TimeSpan.FromMinutes(1) };
        var source = new SheetsFinanceSource(new GoogleSheetsClient(new HttpClient(google), Key(), clock), options, clock, NullLogger<SheetsFinanceSource>.Instance);
        using var gone = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ReadAsync(gone.Token));
    }

    [Theory]
    [InlineData("{ not json", "isn't valid JSON")]
    [InlineData("{\"client_email\":\"a@b.c\"}", "needs client_email and private_key")]
    [InlineData("{\"client_email\":\"a@b.c\",\"private_key\":\"garbage\"}", "private_key can't be read")]
    public void A_bad_key_is_explained_not_thrown_at_startup(string json, string expected)
    {
        var (key, problem) = FinanceServices.ReadKey(new FinanceOptions { SpreadsheetId = SheetId, ServiceAccountJson = json });
        Assert.Null(key);
        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_key_file_is_explained()
    {
        var (key, problem) = FinanceServices.ReadKey(new FinanceOptions { SpreadsheetId = SheetId, ServiceAccountKeyFile = "/nowhere/key.json" });
        Assert.Null(key);
        Assert.Contains("wasn't found", problem, StringComparison.Ordinal);
    }
}

public class SheetLiteralTests
{
    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("+label", "'+label")]
    [InlineData("@label", "'@label")]
    [InlineData("Groceries", "Groceries")]
    public void Imported_text_cannot_become_a_formula(string value, string expected) =>
        Assert.Equal(expected, SheetsFinanceSource.Literal(value));

    [Fact]
    public void A_mail_description_is_literal_but_the_existing_sheet_formula_is_carried_down()
    {
        var row = new NewTransaction(new DateOnly(2026, 12, 31), "=1+1", 12m, "Expense", null, null, null, null, "Mail", "");
        Assert.Equal("'=1+1", SheetsFinanceSource.Cell("Description", row, null, 5, 6));
        Assert.Equal("=A6", SheetsFinanceSource.Cell("Net spending", row, "=A5", 5, 6));
    }
}
