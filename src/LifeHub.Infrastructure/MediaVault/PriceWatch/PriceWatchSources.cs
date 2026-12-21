using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

/// <summary>What one source found for a watch: a price, or why there isn't one.</summary>
public sealed record SourceResult(PriceQuote? Quote, string? Problem)
{
    public static SourceResult Found(PriceQuote quote) => new(quote, null);
    public static SourceResult Missing(string problem) => new(null, problem);
}

/// <summary>Where the price watch looks prices up (decision 076). Each source handles some kinds of item.</summary>
public interface IPriceWatchSource
{
    string Name { get; }
    IReadOnlyCollection<PriceWatchKind> Kinds { get; }
    bool IsConfigured { get; }
    /// <summary>Shown when the source isn't set up: what's off, in a few words.</summary>
    string NotSetUp { get; }
    Task<SourceResult> CheckAsync(Core.MediaVault.Entities.PriceWatch watch, CancellationToken cancellationToken);
}
