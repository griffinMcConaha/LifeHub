using LifeHub.Core.Finance;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// Stands in for the budget sheet when one is configured but its Google key can't be used (missing
/// file, broken JSON, unreadable private key). Every read says why and shows no figures, so the
/// rest of LifeHub keeps working while the key is fixed.
/// </summary>
public sealed partial class UnavailableFinanceSource : IFinanceSource
{
    private readonly string _problem;
    private readonly TimeProvider _clock;

    public UnavailableFinanceSource(FinanceOptions options, string problem, TimeProvider clock, ILogger<UnavailableFinanceSource> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _problem = problem;
        _clock = clock;
        Name = $"{options.DisplayName} (Google Sheets)";
        LogKeyUnusable(logger, problem);
    }

    public string Name { get; }
    public bool IsSample => false;
    public bool CanWrite => false;

    public Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(FinanceSnapshot.Empty(Name, _clock.GetUtcNow(), _problem));

    public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.Failed, _problem));

    public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.Failed, _problem));

    // The message names the setting, never the key's contents.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Finance is off until the Google key is fixed: {Problem}")]
    private static partial void LogKeyUnusable(ILogger logger, string problem);

    public Task<WriteResult> AppendTransactionsAsync(IReadOnlyList<NewTransaction> rows, CancellationToken cancellationToken) =>
        Task.FromResult(new WriteResult(WriteOutcome.ReadOnly, "Finance isn't connected."));
}
