using LifeHub.Core.Finance;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Options;
using LifeHub.Web.Shell;
using Microsoft.Extensions.Options;
using MudBlazor;

namespace LifeHub.Web.Finance;

/// <summary>Bills due within three days (or late) and transactions waiting for a category.</summary>
public sealed class FinanceNotificationSource(FinanceStore store, IOptions<LifeHubOptions> options, TimeProvider clock) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken)
    {
        // Sample figures outside the demo would be nudges about someone else's money.
        if (store.Source.IsSample && !options.Value.Demo) return [];
        var snapshot = await store.GetAsync(cancellationToken);
        return Build(snapshot, Cash.Today(clock));
    }

    public static IReadOnlyList<ShellNotification> Build(FinanceSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var list = new List<ShellNotification>();
        foreach (var bill in FinanceViews.BillsDue(snapshot, today, 3))
        {
            var amount = bill.Amount is { } a ? Cash.Amount(a) + " · " : "";
            list.Add(new(bill.Name + " " + Cash.DueIn(bill.DueDate!.Value, today).ToLowerInvariant(), amount + "Mark it paid in Recurring once it's gone out.",
                Icons.Material.Rounded.Schedule, "/finance/recurring"));
        }
        var waiting = snapshot.Transactions.Count(t => t.NeedsCategory);
        if (waiting > 0)
        {
            list.Add(new(waiting == 1 ? "1 transaction to categorize" : $"{waiting} transactions to categorize",
                "Suggestions from your sheet's rules are ready to confirm.", Icons.Material.Rounded.Inbox, "/finance#to-review"));
        }
        return list;
    }
}
