using LifeHub.Core.Cavs;
using LifeHub.Infrastructure.Cavs;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.Cavs;

/// <summary>
/// Plan games whose ticket exchange closes within a week and that aren't settled yet: one line each, soonest
/// first. Games marked can't make it come with the swap, ones still undecided with the question.
/// </summary>
public sealed class CavsNotificationSource(CavsService cavs) : INotificationSource
{
    public const int MaxLines = 3;

    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build(await cavs.ToDecideAsync(cancellationToken));

    public static IReadOnlyList<ShellNotification> Build(IEnumerable<GameView> toDecide)
    {
        ArgumentNullException.ThrowIfNull(toDecide);
        var soon = toDecide.Where(v => v.Exchange == ExchangeState.ClosingSoon).OrderBy(v => v.ExchangeClosesLocal).ToList();
        var list = soon.Take(MaxLines).Select(v => new ShellNotification(
            v.Game.Plan == GamePlan.CantMake
                ? $"Swap {CavsViews.Matchup(v.Game)} on the ticket exchange"
                : $"Going to {CavsViews.Matchup(v.Game)}?",
            (v.Game.Plan == GamePlan.CantMake ? "You marked it can't make it. " : "It's in your plan. ")
                + $"The exchange takes it until about {CavsViews.Closes(v.ExchangeClosesLocal)}.",
            Icons.Material.Rounded.SportsBasketball, CavsViews.PageHref)).ToList();
        if (soon.Count > MaxLines)
        {
            list.Add(new($"{soon.Count - MaxLines} more Cavs games to decide", "Their ticket exchange closes this week. They're at the top of Cavs.",
                Icons.Material.Rounded.SportsBasketball, CavsViews.PageHref));
        }
        return list;
    }
}
