using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Data;

/// <summary>
/// The one database for every module. Provider-specific subclasses
/// (<see cref="SqliteLifeHubDbContext"/>, <see cref="PostgresLifeHubDbContext"/>) exist only so
/// each provider keeps its own migration history; application code depends on this type.
/// </summary>
public abstract class LifeHubDbContext : IdentityDbContext<IdentityUser>
{
    protected LifeHubDbContext(DbContextOptions options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        // Each module keeps its EF configuration next to it (Data/MediaVault, later Data/Finance…).
        builder.ApplyConfigurationsFromAssembly(typeof(LifeHubDbContext).Assembly);
    }
}

public sealed class SqliteLifeHubDbContext(DbContextOptions<SqliteLifeHubDbContext> options) : LifeHubDbContext(options);

public sealed class PostgresLifeHubDbContext(DbContextOptions<PostgresLifeHubDbContext> options) : LifeHubDbContext(options);
