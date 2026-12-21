using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.PriceWatch;
using LifeHub.Web.Shell;
using MudBlazor;
using Watch = LifeHub.Core.MediaVault.Entities.PriceWatch;

namespace LifeHub.Web.MediaVault;

/// <summary>Watched items at or under their target (decision 084). Gone once the price rises again or the watch stops.</summary>
public sealed class PriceWatchNotificationSource(PriceWatchService watch) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build(await watch.ListAsync(cancellationToken));

    public static IReadOnlyList<ShellNotification> Build(IReadOnlyList<Watch> watches)
    {
        ArgumentNullException.ThrowIfNull(watches);
        var under = watches.Where(w => w.IsUnderTarget).ToList();
        if (under.Count == 0) return [];
        if (under.Count == 1)
        {
            var w = under[0];
            return [new("Price drop: " + w.Name, PriceWatchRules.Status(w) + ".", Icons.Material.Rounded.TrendingDown, PriceWatchService.PagePath)];
        }
        var names = string.Join(", ", under.Take(3).Select(w => w.Name)) + (under.Count > 3 ? " and more" : "");
        return [new($"{under.Count} prices at your target", names + ".", Icons.Material.Rounded.TrendingDown, PriceWatchService.PagePath)];
    }
}
