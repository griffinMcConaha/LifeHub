using System.Globalization;
using LifeHub.Core.Finance;
using LifeHub.Core.Mail;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Finance;

/// <summary>"Finance:Mail" configuration (decision 078).</summary>
public sealed class FinanceMailOptions
{
    public const string SectionName = "Finance:Mail";

    /// <summary>On whenever a mailbox is set up; set false to stop reading mail for Finance.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Add what's found to the Transactions tab. False shows it in LifeHub only.</summary>
    public bool AddToSheet { get; set; } = true;

    public TimeSpan Every { get; set; } = TimeSpan.FromHours(2);

    /// <summary>How far back each check reads. Mail already handled is skipped.</summary>
    public int LookbackDays { get; set; } = 10;
}

/// <summary>What the last mail check did. Amounts stay in memory; only the counts and time are stored.</summary>
public sealed record FinanceMailRun(
    DateTimeOffset At,
    string? Problem,
    int Read,
    IReadOnlyList<NewTransaction> Added,
    int AlreadyInSheet,
    IReadOnlyList<MailFinding> Bills,
    IReadOnlyList<MailFinding> PayWithoutDeposit,
    string? WriteProblem)
{
    public bool Ok => Problem is null && WriteProblem is null;
}

/// <summary>
/// Reads pay, bills and charges from the owner's mail and adds the charges to the budget sheet
/// (decision 078). The sheet stays the master: rows are appended under the last one with Cleared
/// unticked and the mail's tag in the notes, so they're easy to find, match to a statement or delete.
/// Bills and pay statements are shown in LifeHub only.
/// </summary>
public sealed partial class FinanceMailSync(
    IMailbox mailbox,
    FinanceStore store,
    PlatformSettings settings,
    IOptions<LifeHubOptions> app,
    FinanceMailOptions options,
    TimeProvider clock,
    ILogger<FinanceMailSync> logger)
{
    private const string HandledKey = "finance.mail.handled";
    private const string LastRunKey = "finance.mail.lastRun";
    private const int MaxRead = 150;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The last check since LifeHub started (null until one has run).</summary>
    public FinanceMailRun? Last { get; private set; }

    /// <summary>Whether mail is read for Finance here: a mailbox, the switch on, and the owner's own sheet (or the demo).</summary>
    public bool IsOn => options.Enabled && mailbox.IsConfigured && (!store.Source.IsSample || app.Value.Demo);

    public string MailboxName => mailbox.Name;

    public TimeSpan Every => options.Every;

    public async Task<FinanceMailRun?> RunAsync(CancellationToken cancellationToken)
    {
        if (!IsOn) return null;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var run = await CheckAsync(cancellationToken);
            Last = run;
            await settings.SetAsync(LastRunKey, string.Create(CultureInfo.InvariantCulture,
                $"{run.At:O}|{run.Added.Count}|{run.AlreadyInSheet}|{(run.Ok ? "ok" : "problem")}"), cancellationToken);
            return run;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>When the last check ran, from the stored summary (survives a restart).</summary>
    public async Task<DateTimeOffset?> LastRunAtAsync(CancellationToken cancellationToken)
    {
        if (Last is { } last) return last.At;
        var stored = await settings.GetAsync(LastRunKey, cancellationToken);
        return stored?.Split('|')[0] is { } at && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when) ? when : null;
    }

    private async Task<FinanceMailRun> CheckAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var snapshot = await store.GetAsync(ct, refresh: true);
        if (snapshot.Failed) return new(now, "The budget sheet couldn't be read, so mail wasn't checked.", 0, [], 0, [], [], null);

        var mail = await mailbox.SearchAsync(FinanceMail.Query(options.LookbackDays), MaxRead, ct);
        if (!mail.Ok) return new(now, mail.Problem, 0, [], 0, [], [], null);

        var accounts = snapshot.Accounts.Select(a => a.Name).ToList();
        var findings = mail.Messages.Select(m => FinanceMail.Read(m, accounts, clock.LocalTimeZone)).OfType<MailFinding>().ToList();
        var handled = await HandledAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var plan = FinanceMail.Plan(findings, snapshot, handled.Keys.ToHashSet(StringComparer.Ordinal), today);

        string? writeProblem = null;
        var added = new List<NewTransaction>();
        if (plan.ToAdd.Count > 0 && options.AddToSheet)
        {
            var rows = plan.ToAdd.Select(x => x.Row).ToList();
            var result = await store.AppendTransactionsAsync(rows, ct);
            if (result.Ok)
            {
                added.AddRange(rows);
                foreach (var (f, _) in plan.ToAdd) handled[f.Marker] = today;
            }
            else
            {
                writeProblem = result.Message;
            }
        }
        foreach (var f in plan.AlreadyInSheet) handled.TryAdd(f.Marker, today);
        await SaveHandledAsync(handled, today, ct);
        LogChecked(logger, mail.Messages.Count, findings.Count, added.Count);
        return new(now, null, mail.Messages.Count, added, plan.AlreadyInSheet.Count, plan.BillsNotInSheet, plan.PayWithoutDeposit, writeProblem);
    }

    /// <summary>Mail tags LifeHub has handled, with the day: a row the owner deleted isn't added back while its mail is still in the window.</summary>
    private async Task<Dictionary<string, DateOnly>> HandledAsync(CancellationToken ct)
    {
        var result = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var stored = await settings.GetAsync(HandledKey, ct);
        foreach (var entry in (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split('@');
            if (parts.Length == 2 && DateOnly.TryParseExact(parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                result[parts[0]] = day;
        }
        return result;
    }

    private Task SaveHandledAsync(Dictionary<string, DateOnly> handled, DateOnly today, CancellationToken ct)
    {
        // Keep tags a little longer than the window, newest first, within the setting's 2,000 characters.
        var keep = handled.Where(kv => kv.Value.DayNumber >= today.DayNumber - (options.LookbackDays + 5))
            .OrderByDescending(kv => kv.Value)
            .Select(kv => $"{kv.Key}@{kv.Value:yyyyMMdd}")
            .Aggregate((Text: "", Full: false), (acc, e) => acc.Full || acc.Text.Length + e.Length + 1 > 1_990 ? (acc.Text, true) : (acc.Text.Length == 0 ? e : acc.Text + "," + e, false))
            .Text;
        return settings.SetAsync(HandledKey, keep, ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Finance mail check: {Read} read, {Found} about money, {Added} added to the sheet.")]
    private static partial void LogChecked(ILogger logger, int read, int found, int added);
}

/// <summary>Runs the mail check every <see cref="FinanceMailOptions.Every"/>, starting a couple of minutes after start-up.</summary>
public sealed partial class FinanceMailSyncService(FinanceMailSync sync, TimeProvider clock, ILogger<FinanceMailSyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!sync.IsOn) return;
        await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await sync.RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex.GetType().Name);
            }
            await Task.Delay(sync.Every, clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Finance mail check failed ({Error}).")]
    private static partial void LogFailed(ILogger logger, string error);
}
