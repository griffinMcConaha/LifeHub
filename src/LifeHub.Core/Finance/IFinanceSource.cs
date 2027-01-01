namespace LifeHub.Core.Finance;

public enum WriteOutcome
{
    Written,
    /// <summary>The row changed in the sheet since it was shown (someone edited or sorted it).</summary>
    RowChanged,
    /// <summary>The cell holds a formula; LifeHub never overwrites one.</summary>
    FormulaCell,
    /// <summary>This source can't write (sample data, or read-only access).</summary>
    ReadOnly,
    Failed,
}

public sealed record WriteResult(WriteOutcome Outcome, string Message)
{
    public bool Ok => Outcome == WriteOutcome.Written;
}

/// <summary>Where finance data comes from: the owner's Google Sheet, or sample data.</summary>
public interface IFinanceSource
{
    /// <summary>Shown under the page title ("Griffin Budget (Google Sheets)" or "Sample data").</summary>
    string Name { get; }

    bool IsSample { get; }

    /// <summary>Whether confirmed writes are possible.</summary>
    bool CanWrite { get; }

    Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken);

    /// <summary>Sets Category (and Need / Want when given) on the transaction's row.</summary>
    Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken);

    /// <summary>Ticks the bill's Paid box.</summary>
    Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken);

    /// <summary>Marks a recurring table row inactive. It does not cancel a service or move money.</summary>
    Task<WriteResult> StopRecurringAsync(RecurringCharge charge, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "This source can't update recurring status."));

    /// <summary>Stops tracking an individual bill occurrence without changing its Paid box.</summary>
    Task<WriteResult> StopBillAsync(UpcomingBill bill, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "This source can't update bill status."));

    /// <summary>
    /// Adds rows under the last transaction (decision 080: rows found in the owner's mail). Only
    /// empty rows are written, the sheet's per-row formulas are carried down, and nothing above is touched.
    /// </summary>
    Task<WriteResult> AppendTransactionsAsync(IReadOnlyList<NewTransaction> rows, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "This source can't add rows."));
}
