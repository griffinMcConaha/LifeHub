using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Platform;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Discogs;

/// <summary>Checks Discogs prices every 6 hours (a few minutes after start-up when it's overdue).</summary>
public sealed partial class PriceRefreshService(DiscogsSync sync, PlatformSettings settings, TimeProvider clock, ILogger<PriceRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupGrace = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(StartupGrace, clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var last = await settings.GetDateAsync(SettingKeys.PriceRefreshLastRun, stoppingToken);
            var wait = DiscogsSync.DelayUntilNext(last, clock.GetUtcNow().UtcDateTime);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, clock, stoppingToken);
                continue;
            }
            try
            {
                await sync.RefreshPricesAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
                // Don't hammer Discogs after an unexpected failure: try again at the next check.
                await Task.Delay(DiscogsSync.RefreshEvery, clock, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Price check failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
