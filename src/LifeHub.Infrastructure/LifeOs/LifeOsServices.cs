using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Infrastructure.LifeOs;

public static class LifeOsServices
{
    public static IServiceCollection AddLifeOs(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LifeOsOptions>(configuration.GetSection(LifeOsOptions.SectionName));
        services.AddSingleton<LifeOsService>();
        services.AddSingleton<HomeCareService>();
        services.AddSingleton<TaskRoutinesService>();
        services.AddSingleton<LifeOsLogsService>();
        services.AddSingleton<LearningService>();
        services.AddSingleton<CardDrafter>();
        services.AddSingleton<ExplanationChecker>();
        services.AddSingleton<StudySessionPlanner>();
        services.AddHostedService<StudySessionService>();
        services.AddSingleton<PccImporter>();
        services.AddSingleton<LifeOsSampleData>();
        return services;
    }
}
