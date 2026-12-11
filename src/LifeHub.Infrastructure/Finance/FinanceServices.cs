using LifeHub.Core.Finance;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Finance;

public static class FinanceServices
{
    private const string Google = "google-sheets";

    /// <summary>
    /// The real sheet when Finance:SpreadsheetId and a service-account key are set (and not in demo
    /// mode); sample data otherwise, labelled as such on every Finance page.
    /// </summary>
    public static IServiceCollection AddFinance(this IServiceCollection services, IConfiguration configuration, LifeHubOptions app)
    {
        services.Configure<FinanceOptions>(configuration.GetSection(FinanceOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<FinanceOptions>>().Value);

        var options = new FinanceOptions();
        configuration.GetSection(FinanceOptions.SectionName).Bind(options);
        // The Google client is shared: Finance reads the budget with it, and LifeOS's one-time
        // import reads the Command Center backup with it. Registered whenever a key is set.
        var hasKey = !app.Demo && options.LoadKeyJson() is not null;
        if (hasKey)
        {
            services.AddHttpClient(Google, http => http.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
                .AddStandardResilienceHandler(o =>
                {
                    o.Retry.MaxRetryAttempts = 2;
                    o.Retry.Delay = TimeSpan.FromSeconds(1);
                    o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(20);
                    o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(45);
                    // Must be at least twice AttemptTimeout, or options validation stops the app.
                    o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
                });
            services.AddSingleton(sp =>
            {
                var o = sp.GetRequiredService<FinanceOptions>();
                var json = o.LoadKeyJson() ?? throw new InvalidOperationException("Finance:ServiceAccountKeyFile doesn't exist.");
                return new GoogleSheetsClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Google), ServiceAccountKey.Parse(json), sp.GetRequiredService<TimeProvider>());
            });

            // Google Calendar writes use the same key, with their own token for the Calendar scope.
            if (!string.IsNullOrWhiteSpace(configuration[$"{Calendar.GoogleCalendarOptions.SectionName}:CalendarId"]))
            {
                services.AddSingleton(sp =>
                {
                    var json = sp.GetRequiredService<FinanceOptions>().LoadKeyJson()!;
                    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(Google);
                    var tokens = new GoogleTokenSource(http, ServiceAccountKey.Parse(json), Calendar.GoogleCalendarClient.Scope, sp.GetRequiredService<TimeProvider>());
                    return new Calendar.GoogleCalendarClient(http, tokens);
                });
            }
        }

        if (app.Demo || !options.IsConfigured)
        {
            services.AddSingleton<IFinanceSource, SampleFinanceSource>();
        }
        else
        {
            services.AddSingleton<IFinanceSource>(sp => new SheetsFinanceSource(
                sp.GetRequiredService<GoogleSheetsClient>(), sp.GetRequiredService<FinanceOptions>(),
                sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<SheetsFinanceSource>>()));
        }
        services.AddSingleton<FinanceStore>();
        return services;
    }
}
