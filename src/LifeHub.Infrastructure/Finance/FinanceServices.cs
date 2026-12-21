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
        // import reads the Command Center backup with it. Registered whenever a usable key is set.
        // A bad or missing key never stops LifeHub from starting: Finance says what's wrong instead.
        var (key, keyProblem) = app.Demo ? (null, null) : ReadKey(options);
        if (key is not null)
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
                new GoogleSheetsClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Google), key, sp.GetRequiredService<TimeProvider>()));

            // Google Calendar writes use the same key, with their own token for the Calendar scope.
            if (!string.IsNullOrWhiteSpace(configuration[$"{Calendar.GoogleCalendarOptions.SectionName}:CalendarId"]))
            {
                services.AddSingleton(sp =>
                {
                    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(Google);
                    var tokens = new GoogleTokenSource(http, key, Calendar.GoogleCalendarClient.Scope, sp.GetRequiredService<TimeProvider>());
                    return new Calendar.GoogleCalendarClient(http, tokens);
                });
            }
        }

        if (app.Demo || !options.IsConfigured)
        {
            services.AddSingleton<IFinanceSource, SampleFinanceSource>();
        }
        else if (key is null)
        {
            services.AddSingleton<IFinanceSource>(sp => new UnavailableFinanceSource(
                sp.GetRequiredService<FinanceOptions>(), keyProblem!, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<UnavailableFinanceSource>>()));
        }
        else
        {
            services.AddSingleton<IFinanceSource>(sp => new SheetsFinanceSource(
                sp.GetRequiredService<GoogleSheetsClient>(), sp.GetRequiredService<FinanceOptions>(),
                sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<SheetsFinanceSource>>()));
        }
        services.AddSingleton<FinanceStore>();

        // Pay, bills and charges from the owner's mail (decision 080), through the one mail link.
        var mail = new FinanceMailOptions();
        configuration.GetSection(FinanceMailOptions.SectionName).Bind(mail);
        services.AddSingleton(mail);
        services.AddSingleton<FinanceMailSync>();
        services.AddHostedService<FinanceMailSyncService>();
        return services;
    }

    /// <summary>The key, or why it can't be used. Never throws.</summary>
    internal static (ServiceAccountKey? Key, string? Problem) ReadKey(FinanceOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ServiceAccountJson) && string.IsNullOrWhiteSpace(options.ServiceAccountKeyFile)) return (null, null);
        string? json;
        try
        {
            json = options.LoadKeyJson();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, "The Google service-account key file couldn't be opened. Check Finance:ServiceAccountKeyFile and its permissions.");
        }
        if (json is null) return (null, "The Google service-account key file wasn't found. Check Finance:ServiceAccountKeyFile.");
        try
        {
            return (ServiceAccountKey.Parse(json), null);
        }
        catch (InvalidOperationException e)
        {
            return (null, e.Message);
        }
    }
}
