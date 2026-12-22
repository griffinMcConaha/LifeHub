using LifeHub.Web.Shell;
using MudBlazor;
using MudBlazor.Services;

namespace LifeHub.Web.Startup;

public static class UiExtensions
{
    public static IServiceCollection AddLifeHubUi(this IServiceCollection services)
    {
        services.AddRazorComponents()
            .AddInteractiveServerComponents();

        services.AddMudServices(o =>
        {
            o.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomCenter;
            o.SnackbarConfiguration.VisibleStateDuration = 7000;
            o.SnackbarConfiguration.ShowCloseIcon = true;
            o.SnackbarConfiguration.PreventDuplicates = false;
            o.SnackbarConfiguration.SnackbarVariant = Variant.Filled;
        });

        // The Shortcuts API accepts and returns enum names ("weekly"), not numbers.
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase)));

        services.AddScoped<ShellState>();
        services.AddSingleton<Insights.AskConversationStore>();
        services.AddScoped<Insights.AskChat>();
        services.AddSingleton<IPaletteProvider, MediaVault.MediaVaultPaletteProvider>();
        services.AddSingleton<IPaletteProvider, LifeOs.LifeOsPaletteProvider>();
        services.AddSingleton<IPaletteProvider, Insights.InsightsPaletteProvider>();
        services.AddSingleton<INotificationSource, PlatformNotificationSource>();
        services.AddSingleton<INotificationSource, MediaVaultNotificationSource>();
        services.AddSingleton<INotificationSource, Finance.FinanceNotificationSource>();
        services.AddSingleton<INotificationSource, LifeOs.LifeOsNotificationSource>();
        services.AddSingleton<INotificationSource, LifeOs.LifeOsLogsNotificationSource>();
        services.AddSingleton<INotificationSource, MediaVault.LoanNotificationSource>();
        services.AddSingleton<INotificationSource, MediaVault.PriceWatchNotificationSource>();
        services.AddSingleton<INotificationSource, Insights.ReminderNotificationSource>();
        services.AddSingleton<INotificationSource, Cavs.CavsNotificationSource>();
        return services;
    }
}
