using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.MediaVault;

/// <summary>Records past their back-by day (decision 049). Loans with no back-by day never ring.</summary>
public sealed class LoanNotificationSource(LoanService loans) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build(await loans.OutAsync(cancellationToken));

    public static IReadOnlyList<ShellNotification> Build(IReadOnlyList<LoanView> outNow)
    {
        ArgumentNullException.ThrowIfNull(outNow);
        var late = outNow.Where(v => v.Overdue).ToList();
        if (late.Count == 0) return [];
        if (late.Count == 1)
        {
            var v = late[0];
            return [new($"Ask {v.Borrower} for {v.Title} back", $"Lent {v.DaysOut} {(v.DaysOut == 1 ? "day" : "days")} ago.", Icons.Material.Rounded.Handshake, "/media/loans")];
        }
        var who = late.Select(v => v.Borrower).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var detail = who.Count == 1 ? $"All with {who[0]}." : $"With {string.Join(", ", who.Take(3))}{(who.Count > 3 ? " and others" : "")}.";
        return [new($"{late.Count} records to get back", detail, Icons.Material.Rounded.Handshake, "/media/loans")];
    }
}
