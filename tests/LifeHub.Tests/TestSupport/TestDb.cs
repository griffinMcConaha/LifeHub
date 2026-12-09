using LifeHub.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Tests.TestSupport;

/// <summary>An in-memory SQLite database with the real migrations applied.</summary>
public sealed class TestDb : IDbContextFactory<LifeHubDbContext>, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<SqliteLifeHubDbContext> _options;

    public TestDb()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<SqliteLifeHubDbContext>().UseSqlite(_connection).Options;
        using var db = CreateDbContext();
        db.Database.Migrate();
    }

    public LifeHubDbContext CreateDbContext() => new SqliteLifeHubDbContext(_options);

    public void Dispose() => _connection.Dispose();
}
