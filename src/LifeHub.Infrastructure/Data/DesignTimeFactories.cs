using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LifeHub.Infrastructure.Data;

// Used only by `dotnet ef migrations add`. See docs/development.md.

internal sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<SqliteLifeHubDbContext>
{
    public SqliteLifeHubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqliteLifeHubDbContext>().UseSqlite("Data Source=design.db").Options);
}

internal sealed class PostgresDesignTimeFactory : IDesignTimeDbContextFactory<PostgresLifeHubDbContext>
{
    public PostgresLifeHubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PostgresLifeHubDbContext>().UseNpgsql("Host=localhost;Database=lifehub_design").Options);
}
