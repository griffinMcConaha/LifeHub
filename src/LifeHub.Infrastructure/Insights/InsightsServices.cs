using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.Insights.Delivery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.Insights;

public static class InsightsServices
{
    public static IServiceCollection AddInsights(this IServiceCollection services, IConfiguration configuration, bool demo)
    {
        services.AddSingleton<ReminderService>();
        services.AddSingleton<InsightService>();
        services.AddSingleton<YearReviewService>();
        services.AddSingleton<SundayReviewService>();
        services.AddSingleton<Calendar.CalendarFeedService>();
        services.Configure<Calendar.GoogleCalendarOptions>(configuration.GetSection(Calendar.GoogleCalendarOptions.SectionName));
        services.AddSingleton<Calendar.GoogleCalendarWriter>();
        if (!demo) services.AddHostedService<Calendar.GoogleCalendarSyncService>();
        // Reading Google and Apple calendars through their private links (decision 085).
        services.AddHttpClient(Calendar.LinkedCalendarService.ClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(30);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LifeHub-Calendar/1.0");
        });
        services.AddSingleton<Calendar.LinkedCalendarService>();
        if (!demo) services.AddHostedService<Calendar.LinkedCalendarRefreshService>();

        services.Configure<ReminderDeliveryOptions>(configuration.GetSection(ReminderDeliveryOptions.SectionName));
        services.AddHttpClient(NtfyChannel.ClientName, http => http.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IReminderChannel, NtfyChannel>();
        services.AddSingleton<IReminderChannel, EmailChannel>();
        services.AddSingleton<ReminderDispatcher>();
        services.AddSingleton<DigestService>();
        // The public demo never sends anything anywhere.
        if (!demo) services.AddHostedService<ReminderDispatchService>();

        // The hobby roundup (decision 086): feeds read on this server, never in the demo.
        services.AddHttpClient(RoundupService.ClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LifeHub/1.0 (self-hosted feed reader)");
        });
        services.AddSingleton<RoundupService>();
        services.AddSingleton<MailFollowUpService>();
        if (!demo) services.AddHostedService<RoundupRefreshService>();

        // Ask: built-in rules always; a local Ollama model only when Ask:OllamaUrl is set.
        services.Configure<AskOptions>(configuration.GetSection(AskOptions.SectionName));
        services.AddHttpClient(OllamaInterpreter.ClientName, http => http.Timeout = TimeSpan.FromMinutes(5));
        services.AddSingleton<OllamaInterpreter>();
        services.AddSingleton<AskService>();
        return services;
    }
}
