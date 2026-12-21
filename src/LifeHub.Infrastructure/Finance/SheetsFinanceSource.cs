using LifeHub.Core.Finance;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// The owner's budget workbook in Google Sheets. Reads the tabs in one batch; writes one or two
/// cells at a time, only after re-reading the row to check it is still the one the owner saw and
/// that the target cell isn't a formula.
/// </summary>
public sealed partial class SheetsFinanceSource(GoogleSheetsClient client, FinanceOptions options, TimeProvider clock, ILogger<SheetsFinanceSource> logger) : IFinanceSource
{
    private readonly string _id = options.SpreadsheetId!;
    // Column letters as of the last read, so a write targets the header the owner sees, wherever it sits.
    private Dictionary<string, string> _txColumns = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The Budget section each category already uses in the sheet, for rows whose section is typed, not a formula.</summary>
    private Dictionary<string, string> _sectionByCategory = new(StringComparer.OrdinalIgnoreCase);
    private const string BudgetSectionColumn = "Budget section";
    private string? _billNameColumn;

    public string Name => $"{options.DisplayName} (Google Sheets)";

    /// <summary>The email to share the sheet with (as Editor, or Viewer for read-only).</summary>
    public string ServiceAccountEmail => client.ServiceAccountEmail;
    public bool IsSample => false;
    public bool CanWrite => options.AllowWrites;

    public async Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        // One deadline for the whole read (token and values), so a stuck Google holds a page for
        // seconds, not the minute and a half the retries alone would allow.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.ReadTimeout);
        try
        {
            var tabs = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(await client.BatchGetAsync(_id, BudgetSheet.Ranges, deadline.Token), StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var (tab, figures) in await client.BatchGetAsync(_id, [BudgetSheet.DashboardRange], deadline.Token)) tabs[tab] = figures;
            }
            catch (SheetsException)
            {
                // No Dashboard tab (or it was renamed): the pages lead with LifeHub's own sentence instead.
            }
            var snapshot = BudgetSheet.Parse(tabs, clock.GetUtcNow(), Name);
            if (tabs.TryGetValue(BudgetSheet.TransactionsTab, out var grid))
            {
                var first = SheetTable.Read(grid, ["Date", "Description", "Amount", "Category"], "Date").FirstOrDefault();
                if (first is not null)
                {
                    _txColumns = new[] { "Date", "Description", "Amount", BudgetSheet.CategoryColumn, BudgetSheet.NeedWantColumn, BudgetSectionColumn }
                        .Select(c => (c, letter: first.ColumnLetter(c)))
                        .Where(x => x.letter is not null)
                        .ToDictionary(x => x.c, x => x.letter!, StringComparer.OrdinalIgnoreCase);
                }
            }
            _sectionByCategory = snapshot.Transactions
                .Where(t => t.Category is not null && !t.NeedsCategory && t.BudgetSection is { Length: > 0 } section
                    && !string.Equals(section, "Uncategorized", StringComparison.OrdinalIgnoreCase))
                .GroupBy(t => t.Category!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.GroupBy(t => t.BudgetSection!).OrderByDescending(x => x.Count()).First().Key, StringComparer.OrdinalIgnoreCase);
            if (tabs.TryGetValue(BudgetSheet.BillsTab, out var bills))
            {
                _billNameColumn = SheetTable.Read(bills, ["Name", "Due date", "Paid"], "Name").FirstOrDefault()?.ColumnLetter("Name");
            }
            return snapshot;
        }
        catch (Exception e) when (e is SheetsException or HttpRequestException or System.Text.Json.JsonException or Polly.ExecutionRejectedException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Never log cell values: only that the read failed and why.
            LogReadFailed(logger, e.GetType().Name, (e as SheetsException)?.Status ?? 0);
            return FinanceSnapshot.Empty(Name, clock.GetUtcNow(), e is SheetsException s ? s.Message : "Couldn't reach Google Sheets. Showing nothing rather than old numbers; try again in a minute.");
        }
    }

    public async Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (!CanWrite) return new(WriteOutcome.ReadOnly, "Writing to the sheet is turned off (Finance:AllowWrites).");
        if (!_txColumns.TryGetValue(BudgetSheet.CategoryColumn, out var catCol)
            || !_txColumns.TryGetValue("Date", out var dateCol) || !_txColumns.TryGetValue("Description", out var descCol) || !_txColumns.TryGetValue("Amount", out var amtCol))
            return new(WriteOutcome.Failed, "Read the sheet again first.");

        var tab = Quote(BudgetSheet.TransactionsTab);
        var row = transaction.SheetRow;
        try
        {
            // 1. Is this still the same transaction? (A sort or an inserted row would move it.)
            var date = await CellAsync($"{tab}!{dateCol}{row}", formulas: false, cancellationToken);
            var desc = await CellAsync($"{tab}!{descCol}{row}", formulas: false, cancellationToken);
            var amount = await CellAsync($"{tab}!{amtCol}{row}", formulas: false, cancellationToken);
            if (SheetValues.Date(date) != transaction.Date || !string.Equals(desc?.Trim(), transaction.Description, StringComparison.Ordinal) || SheetValues.Money(amount) != transaction.Amount)
                return new(WriteOutcome.RowChanged, "That row changed in the sheet since it was shown. Nothing was written; the list has been refreshed.");

            // 2. Never overwrite a formula.
            var targets = new List<(string Column, string Value)> { (catCol, category) };
            if (!string.IsNullOrWhiteSpace(needWant) && _txColumns.TryGetValue(BudgetSheet.NeedWantColumn, out var nwCol)) targets.Add((nwCol, needWant));
            foreach (var (col, _) in targets)
            {
                if ((await CellAsync($"{tab}!{col}{row}", formulas: true, cancellationToken))?.StartsWith('=') == true)
                    return new(WriteOutcome.FormulaCell, "That cell is a formula in the sheet, so LifeHub left it alone.");
            }

            // 3. A typed "Uncategorized" (or blank) Budget section would keep the row in the queue, so it
            //    takes the section that category already has elsewhere in the sheet. A formula is left alone.
            if (_txColumns.TryGetValue(BudgetSectionColumn, out var secCol) && _sectionByCategory.TryGetValue(category, out var section))
            {
                var current = await CellAsync($"{tab}!{secCol}{row}", formulas: true, cancellationToken);
                if (string.IsNullOrWhiteSpace(current) || string.Equals(current.Trim(), "Uncategorized", StringComparison.OrdinalIgnoreCase))
                    targets.Add((secCol, section));
            }

            // 4. Write.
            foreach (var (col, value) in targets)
            {
                await client.UpdateAsync(_id, $"{tab}!{col}{row}", [[value]], cancellationToken);
            }
            return new(WriteOutcome.Written, $"{transaction.Description}: {category}" + (needWant is null ? "" : $", {needWant}"));
        }
        catch (Exception e) when (e is SheetsException or HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            LogWriteFailed(logger, "categorize", (e as SheetsException)?.Status ?? 0);
            return new(WriteOutcome.Failed, e is SheetsException s ? s.Message : "Couldn't reach Google Sheets. Nothing was written.");
        }
    }

    public async Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bill);
        if (!CanWrite) return new(WriteOutcome.ReadOnly, "Writing to the sheet is turned off (Finance:AllowWrites).");
        if (bill.PaidColumn is null || _billNameColumn is null) return new(WriteOutcome.Failed, "The Paid column wasn't found. Read the sheet again first.");
        var tab = Quote(BudgetSheet.BillsTab);
        try
        {
            var name = await CellAsync($"{tab}!{_billNameColumn}{bill.SheetRow}", formulas: false, cancellationToken);
            if (!string.Equals(name?.Trim(), bill.Name, StringComparison.Ordinal))
                return new(WriteOutcome.RowChanged, "That bill moved in the sheet since it was shown. Nothing was written; the list has been refreshed.");
            var cell = $"{tab}!{bill.PaidColumn}{bill.SheetRow}";
            if ((await CellAsync(cell, formulas: true, cancellationToken))?.StartsWith('=') == true)
                return new(WriteOutcome.FormulaCell, "Paid is a formula for that bill, so LifeHub left it alone.");
            await client.UpdateAsync(_id, cell, [[true]], cancellationToken);
            return new(WriteOutcome.Written, $"{bill.Name} marked paid");
        }
        catch (Exception e) when (e is SheetsException or HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            LogWriteFailed(logger, "mark paid", (e as SheetsException)?.Status ?? 0);
            return new(WriteOutcome.Failed, e is SheetsException s ? s.Message : "Couldn't reach Google Sheets. Nothing was written.");
        }
    }

    public async Task<WriteResult> AppendTransactionsAsync(IReadOnlyList<NewTransaction> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0) return new(WriteOutcome.Written, "Nothing to add");
        if (!CanWrite) return new(WriteOutcome.ReadOnly, "Writing to the sheet is turned off (Finance:AllowWrites).");
        if (rows.Count > MaxAppend) return new(WriteOutcome.Failed, $"LifeHub adds at most {MaxAppend} rows at a time.");
        var tab = Quote(BudgetSheet.TransactionsTab);
        try
        {
            // 1. Where the table is now, and its last row (the sheet may have been sorted or added to since the last read).
            var grids = await client.BatchGetAsync(_id, [BudgetSheet.Ranges[0]], cancellationToken);
            if (!grids.TryGetValue(BudgetSheet.TransactionsTab, out var grid)) return new(WriteOutcome.Failed, "The Transactions tab wasn't found.");
            var header = SheetTable.HeaderRow(grid, ["Date", "Description", "Amount", "Type"]);
            var existing = SheetTable.Read(grid, ["Date", "Description", "Amount", "Type"], "Date");
            if (header is null || existing.Count == 0) return new(WriteOutcome.Failed, "The Transactions table wasn't found.");
            var names = header.Value.Names;
            var last = existing[^1].SheetRow;
            var first = last + 1;
            var end = first + rows.Count - 1;
            var lastLetter = SheetTable.Letter(names.Count - 1);

            // 2. The rows being written must be empty, so nothing the owner typed is ever overwritten.
            var target = await client.GetAsync(_id, $"{tab}!A{first}:{lastLetter}{end}", formulas: false, cancellationToken);
            if (target.Any(r => r.Any(c => !string.IsNullOrWhiteSpace(c))))
                return new(WriteOutcome.RowChanged, "The rows under the last transaction aren't empty, so nothing was added.");

            // 3. The last row's formulas (Net spending, Cash Month…) are carried down to each new row.
            var template = (await client.GetAsync(_id, $"{tab}!A{last}:{lastLetter}{last}", formulas: true, cancellationToken)).FirstOrDefault() ?? [];
            var values = rows.Select((r, i) => (IReadOnlyList<object>)names.Select((name, c) =>
                Cell(name, r, c < template.Count ? template[c] : null, last, first + i)).ToList()).ToList();
            await client.UpdateAsync(_id, $"{tab}!A{first}:{lastLetter}{end}", values, cancellationToken);
            return new(WriteOutcome.Written, rows.Count == 1 ? "1 row added" : $"{rows.Count} rows added");
        }
        catch (Exception e) when (e is SheetsException or HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException)
        {
            LogWriteFailed(logger, "append", (e as SheetsException)?.Status ?? 0);
            return new(WriteOutcome.Failed, e is SheetsException s ? s.Message : "Couldn't reach Google Sheets. Nothing was written.");
        }
    }

    private const int MaxAppend = 25;

    /// <summary>The value for one cell of a new row: a column LifeHub fills, the template's formula moved down, or blank.</summary>
    internal static object Cell(string column, NewTransaction row, string? templateCell, int templateRow, int newRow)
    {
        static string D(DateOnly d) => d.ToString("M/d/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        object? value = column.Trim().ToUpperInvariant() switch
        {
            "DATE" => D(row.Date),
            "DESCRIPTION" => row.Description,
            "AMOUNT" => row.Amount,
            "TYPE" => row.Type,
            "CATEGORY" => row.Category,
            "ACCOUNT" => row.Account,
            "NEED / WANT" => row.NeedWant,
            "RECURRING?" => "No",
            "SOURCE" => row.Source,
            "CLEARED?" => false,
            "SPENDING MONTH" => D(new DateOnly(row.Date.Year, row.Date.Month, 1)),
            "BUDGET SECTION" => row.BudgetSection,
            "TRANSACTION NOTES" => row.Notes,
            _ => null,
        };
        if (templateCell?.StartsWith('=') == true && value is null or "") return MoveFormula(templateCell, templateRow, newRow);
        return value ?? "";
    }

    /// <summary>"=IF(A956="",…C956…)" for row 958: references to the template's own row move with it; absolute ones ($A$5) don't.</summary>
    internal static string MoveFormula(string formula, int fromRow, int toRow) =>
        RowReference().Replace(formula, m => int.Parse(m.Groups["row"].Value, System.Globalization.CultureInfo.InvariantCulture) == fromRow && m.Groups["abs"].Value.Length == 0
            ? m.Groups["col"].Value + toRow.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : m.Value);

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![A-Za-z0-9_$""])(?<col>\$?[A-Z]{1,3})(?<abs>\$?)(?<row>\d+)(?![\d(])")]
    private static partial System.Text.RegularExpressions.Regex RowReference();

    /// <summary>The value of a single cell.</summary>
    private async Task<string?> CellAsync(string range, bool formulas, CancellationToken ct)
    {
        var grid = await client.GetAsync(_id, range, formulas, ct);
        return grid.Count > 0 && grid[0].Count > 0 ? grid[0][0] : null;
    }

    private static string Quote(string tab) => "'" + tab.Replace("'", "''", StringComparison.Ordinal) + "'";

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the finance sheet failed ({Error}, status {Status}).")]
    private static partial void LogReadFailed(ILogger logger, string error, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Finance sheet write ({Action}) failed, status {Status}.")]
    private static partial void LogWriteFailed(ILogger logger, string action, int status);
}
