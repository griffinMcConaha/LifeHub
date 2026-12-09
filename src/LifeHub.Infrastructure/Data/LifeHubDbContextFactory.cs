using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Data;

/// <summary>Adapts the provider-specific factory so services can ask for <see cref="LifeHubDbContext"/>.</summary>
internal sealed class LifeHubDbContextFactory<TContext>(IDbContextFactory<TContext> inner) : IDbContextFactory<LifeHubDbContext>
    where TContext : LifeHubDbContext
{
    public LifeHubDbContext CreateDbContext() => inner.CreateDbContext();
}
