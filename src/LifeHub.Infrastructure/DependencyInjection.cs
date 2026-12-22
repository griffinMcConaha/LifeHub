using LifeHub.Infrastructure.Cavs;
using LifeHub.Infrastructure.Closet;
using LifeHub.Infrastructure.Mail;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Identity;
using LifeHub.Infrastructure.MediaVault;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LifeHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLifeHubInfrastructure(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<LifeHubOptions>()
            .Bind(configuration.GetSection(LifeHubOptions.SectionName))
            .PostConfigure(o =>
            {
                // LIFEHUB_DEMO=true is the documented switch for the public demo image.
                if (configuration.GetValue<bool>("LIFEHUB_DEMO")) o.Demo = true;
                if (!Path.IsPathRooted(o.StoragePath)) o.StoragePath = Path.Combine(environment.ContentRootPath, o.StoragePath);
            });

        var options = new LifeHubOptions();
        configuration.GetSection(LifeHubOptions.SectionName).Bind(options);
        var connectionString = configuration.GetConnectionString("LifeHub");

        // One shared library snapshot; the interceptor drops it whenever MediaVault data changes.
        services.AddSingleton<LibraryCache>();
        services.AddSingleton<LibraryCacheInterceptor>();

        if (options.Database == DatabaseProvider.Postgres)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("ConnectionStrings:LifeHub is required when LifeHub:Database is Postgres.");
            // The password can come separately (a Docker secret named Postgres__Password) so it
            // never has to sit in an environment variable or compose file.
            var password = configuration["Postgres:Password"];
            if (!string.IsNullOrWhiteSpace(password))
            {
                connectionString = new Npgsql.NpgsqlConnectionStringBuilder(connectionString) { Password = password.Trim() }.ConnectionString;
            }
            services.AddDbContextFactory<PostgresLifeHubDbContext>((sp, o) => o.UseNpgsql(connectionString).AddInterceptors(sp.GetRequiredService<LibraryCacheInterceptor>()));
            services.AddSingleton<IDbContextFactory<LifeHubDbContext>, LifeHubDbContextFactory<PostgresLifeHubDbContext>>();
            services.AddScoped<LifeHubDbContext>(sp => sp.GetRequiredService<PostgresLifeHubDbContext>());
        }
        else
        {
            connectionString = string.IsNullOrWhiteSpace(connectionString)
                ? $"Data Source={Path.Combine(environment.ContentRootPath, "lifehub.db")}"
                : connectionString;
            services.AddDbContextFactory<SqliteLifeHubDbContext>((sp, o) => o.UseSqlite(connectionString).AddInterceptors(sp.GetRequiredService<LibraryCacheInterceptor>()));
            services.AddSingleton<IDbContextFactory<LifeHubDbContext>, LifeHubDbContextFactory<SqliteLifeHubDbContext>>();
            services.AddScoped<LifeHubDbContext>(sp => sp.GetRequiredService<SqliteLifeHubDbContext>());
        }

        services.AddSingleton<OwnerAccountService>();
        services.AddSingleton<Platform.PlatformSettings>();
        services.AddSingleton<Platform.ApiTokens>();
        options.Demo |= configuration.GetValue<bool>("LIFEHUB_DEMO");
        if (options.Demo)
        {
            services.AddSingleton<Platform.DemoReset>();
            services.AddHostedService<Platform.DemoResetService>();
        }
        services.AddMediaVault(configuration, options);
        services.AddMail(configuration, options);
        services.AddFinance(configuration, options);
        services.AddLifeOs(configuration);
        services.AddInsights(configuration, options.Demo);
        services.AddCavs(configuration, options);
        services.AddCloset(options);
        return services;
    }
}
