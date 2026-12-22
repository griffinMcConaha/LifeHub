using LifeHub.Infrastructure.Data;
using LifeHub.Web.Components.Shared;
using Microsoft.AspNetCore.Identity;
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

        var options = scope.ServiceProvider.GetRequiredService<IOptions<LifeHubOptions>>().Value;
        var owner = scope.ServiceProvider.GetRequiredService<OwnerAccountService>();
        if (!await owner.OwnerExistsAsync())
        {
            if (options.Demo) await CreateDemoAccountAsync(scope.ServiceProvider, owner);
            else owner.EnsureSetupCode();
        }

        // A fresh install gets a few fictional sample records (removable in Settings).
        await scope.ServiceProvider.GetRequiredService<SampleData>().EnsureSeededAsync(options.Demo);
        // LifeOS sample tasks and habits only in the demo: a real install starts empty.
        if (options.Demo) await scope.ServiceProvider.GetRequiredService<LifeHub.Infrastructure.LifeOs.LifeOsSampleData>().EnsureSeededAsync();
        if (options.Demo) await scope.ServiceProvider.GetRequiredService<LifeHub.Infrastructure.Cavs.CavsSampleData>().EnsureSeededAsync();
        if (options.Demo) await scope.ServiceProvider.GetRequiredService<LifeHub.Infrastructure.Closet.ClosetSampleData>().EnsureSeededAsync();
    }

    /// <summary>
    /// The public demo's shared sign-in (shown on its sign-in page). Lockout is off for it: with
    /// it on, five wrong guesses by any visitor would lock everyone out.
    /// </summary>
    private static async Task CreateDemoAccountAsync(IServiceProvider services, OwnerAccountService owner)
    {
        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var result = await owner.CreateOwnerAsync(users, DemoAccount.Email, DemoAccount.Password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not create the demo account: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        var user = await users.FindByEmailAsync(DemoAccount.Email);
        await users.SetLockoutEnabledAsync(user!, false);
    }
}
