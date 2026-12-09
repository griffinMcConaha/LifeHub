using System.Globalization;
using LifeHub.Core.Insights;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights.Delivery;

public sealed record SendResult(int Sent, int Failed);

/// <summary>
/// Sends each due reminder once to every configured channel. An occurrence counts as sent when at
/// least one channel took it; if all fail it is tried again on the next pass, within the window.
/// </summary>
public sealed partial class ReminderDispatcher(
    ReminderService reminders,
    IEnumerable<IReminderChannel> channels,
    IOptions<ReminderDeliveryOptions> options,
    ILogger<ReminderDispatcher> logger)
{
    /// <summary>Older than this and it's left alone, so a channel switched on later doesn't send a backlog.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(12);

    public IReadOnlyList<IReminderChannel> Channels { get; } = [.. channels];

    public bool AnyConfigured => Channels.Any(c => c.IsConfigured);

    public async Task<SendResult> SendDueAsync(CancellationToken ct)
    {
        var live = Channels.Where(c => c.IsConfigured).ToList();
        if (live.Count == 0) return new(0, 0);

        var now = reminders.NowLocal;
        var due = ReminderRules.ToSend(await reminders.OpenAsync(ct), now, Window);
        int sent = 0, failed = 0;
        foreach (var r in due)
        {
            var message = MessageFor(r, now, options.Value);
            var ok = false;
            foreach (var channel in live)
            {
                try
                {
                    await channel.SendAsync(message, ct);
                    ok = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The reminder text isn't logged: it's personal.
                    LogFailed(logger, channel.Name, ex.GetType().Name);
                }
            }
            if (ok)
            {
                await reminders.MarkSentAsync(r.Id, ReminderRules.SendAt(r), ct);
                sent++;
            }
            else
            {
                failed++;
            }
        }
        return new(sent, failed);
    }

    /// <summary>Sends a sample through one channel, for the Settings test button.</summary>
    public static Task TestAsync(IReminderChannel channel, ReminderDeliveryOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(options);
        return channel.SendAsync(new("LifeHub test", "Reminders will arrive here.", options.LinkFor("/insights/reminders")), ct);
    }

    public static ReminderMessage MessageFor(Reminder r, DateTime nowLocal, ReminderDeliveryOptions options)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(options);
        var when = ReminderRules.When(r);
        var body = r.Time is { } t && DateOnly.FromDateTime(when) == DateOnly.FromDateTime(nowLocal) && r.SnoozedUntil is null
            ? "Due at " + t.ToString("HH:mm", CultureInfo.InvariantCulture)
            : r.SnoozedUntil is not null ? "Snoozed reminder" : "Due today";
        if (r.Notes is { } notes) body += "\n" + notes;
        var url = r.Link switch
        {
            { } l when l.StartsWith('/') => options.LinkFor(l),
            { } l => l,
            null => options.LinkFor("/insights/reminders"),
        };
        return new(r.Title, body, url);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reminder delivery through {Channel} failed ({Error})")]
    private static partial void LogFailed(ILogger logger, string channel, string error);
}

/// <summary>Checks once a minute for due reminders and the weekly digest. Registered only outside the demo.</summary>
public sealed partial class ReminderDispatchService(ReminderDispatcher dispatcher, DigestService digest, TimeProvider clock, ILogger<ReminderDispatchService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (dispatcher.AnyConfigured)
                {
                    await dispatcher.SendDueAsync(stoppingToken);
                    await digest.SendIfDueAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Reminder dispatch pass failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
