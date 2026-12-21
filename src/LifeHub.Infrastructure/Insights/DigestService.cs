using System.Globalization;
using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights;

/// <summary>
/// The weekly digest: its schedule (stored as settings), a preview, and sending through the same
/// channels as reminders. The digest itself is never stored; it's written fresh each time.
/// </summary>
public sealed partial class DigestService(
    PlatformSettings settings,
    LifeOsService life,
    ReminderService reminders,
    FinanceStore finance,
    LibraryQueries library,
    InsightService insights,
    ReminderDispatcher dispatcher,
    IOptions<ReminderDeliveryOptions> delivery,
    IOptions<LifeHubOptions> options,
    ILogger<DigestService> logger,
    LifeOsLogsService? logs = null)
{
    public const string OnKey = "insights.digest.on";
    public const string DayKey = "insights.digest.day";
    public const string HourKey = "insights.digest.hour";
    public const string LastSentKey = "insights.digest.lastSent";

    private bool Demo => options.Value.Demo;

    /// <summary>Whether there's anywhere to send it. Never in the demo.</summary>
    public bool CanSend => !Demo && dispatcher.AnyConfigured;

    public async Task<DigestSchedule> ScheduleAsync(CancellationToken ct = default)
    {
        var d = DigestSchedule.Default;
        var on = bool.TryParse(await settings.GetAsync(OnKey, ct), out var o) ? o : d.On;
        var day = Enum.TryParse<DayOfWeek>(await settings.GetAsync(DayKey, ct), out var w) && Enum.IsDefined(w) ? w : d.Day;
        var hour = int.TryParse(await settings.GetAsync(HourKey, ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) && h is >= 0 and <= 23 ? h : d.Hour;
        return new(on, day, hour);
    }

    public async Task SaveScheduleAsync(DigestSchedule schedule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        await settings.SetAsync(OnKey, schedule.On ? "true" : "false", ct);
        await settings.SetAsync(DayKey, schedule.Day.ToString(), ct);
        await settings.SetAsync(HourKey, Math.Clamp(schedule.Hour, 0, 23).ToString(CultureInfo.InvariantCulture), ct);
        // Turning it on (or moving it) shouldn't send a slot that has already passed today.
        if (schedule.On) await settings.SetAsync(LastSentKey, Stamp(WeeklyDigest.LastSlot(schedule, reminders.NowLocal)), ct);
    }

    public async Task<DigestText> PreviewAsync(CancellationToken ct = default)
    {
        var money = await finance.OwnAsync(Demo, ct);
        LibrarySnapshot lib;
        var data = new AskData(
            life.Today,
            reminders.NowLocal,
            life.Zone,
            money,
            await life.TasksAsync(7, ct),
            await life.RecentCheckInsAsync(8, ct),
            await reminders.OpenAsync(ct),
            (lib = await library.LoadAsync(ct)).Tiles,
            Logs: logs is null ? null : await logs.DataAsync(ct),
            Loans: LifeHub.Core.MediaVault.Services.Loans.Out(lib.Releases, life.Today));
        var (cards, _) = await insights.CardsAsync(ct);
        return WeeklyDigest.Write(data, cards.FirstOrDefault(c => c.Tone == InsightTone.Watch));
    }

    /// <summary>Sends now to every configured channel, whatever the schedule. Returns how many took it.</summary>
    public async Task<int> SendNowAsync(CancellationToken ct = default)
    {
        if (!CanSend) return 0;
        var text = await PreviewAsync(ct);
        var message = new ReminderMessage(text.Title, text.Body, delivery.Value.LinkFor("/insights/week"), Subject: text.Title);
        var sent = 0;
        foreach (var channel in dispatcher.Channels.Where(c => c.IsConfigured))
        {
            try
            {
                await channel.SendAsync(message, ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The digest's text isn't logged: it's personal.
                LogFailed(logger, channel.Name, ex.GetType().Name);
            }
        }
        return sent;
    }

    /// <summary>Called from the reminder pass each minute: sends this week's digest once, when due.</summary>
    public async Task SendIfDueAsync(CancellationToken ct)
    {
        if (!CanSend) return;
        var schedule = await ScheduleAsync(ct);
        if (!schedule.On) return;
        var last = DateTime.TryParse(await settings.GetAsync(LastSentKey, ct), CultureInfo.InvariantCulture, DateTimeStyles.None, out var l) ? l : (DateTime?)null;
        if (WeeklyDigest.Due(schedule, reminders.NowLocal, last) is not { } slot) return;
        // Recorded even if every channel failed, so a broken channel doesn't retry every minute.
        await settings.SetAsync(LastSentKey, Stamp(slot), ct);
        await SendNowAsync(ct);
    }

    private static string Stamp(DateTime local) => local.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Weekly digest through {Channel} failed ({Error})")]
    private static partial void LogFailed(ILogger logger, string channel, string error);
}
