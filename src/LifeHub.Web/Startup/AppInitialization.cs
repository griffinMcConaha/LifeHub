using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Web.Startup;

public static class AppInitialization
{
    /// <summary>Applies migrations and, when no owner exists yet, prints the first-run setup code.</summary>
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
    }
}
