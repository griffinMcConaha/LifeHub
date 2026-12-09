using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Identity;
using LifeHub.Infrastructure.MediaVault.Seed;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Web.Startup;

public static class AppInitialization
{
    /// <summary>Applies migrations, prints the first-run setup code when no owner exists yet, and seeds sample data once.</summary>
    public static async Task InitializeLifeHubAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LifeHubDbContext>();
        await db.Database.MigrateAsync();

        var owner = scope.ServiceProvider.GetRequiredService<OwnerAccountService>();
        if (!await owner.OwnerExistsAsync())
        {
            owner.EnsureSetupCode();
        }

        // A fresh install gets a few fictional sample records (removable in Settings).
        var options = scope.ServiceProvider.GetRequiredService<IOptions<LifeHubOptions>>().Value;
        await scope.ServiceProvider.GetRequiredService<SampleData>().EnsureSeededAsync(options.Demo);
    }
}
