using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ClaimsPlatform.Api.IntegrationTests;

// Starts one PostgreSQL container and one migrated API for the whole test collection.
// Tests don't reset the database, so each test creates the data it needs and asserts only on that.
public sealed class PostgresFixture : IAsyncLifetime
{
    // Same database user and name as docker-compose.yml, so tests see what local runs see.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17")
        .WithUsername("claims")
        .WithPassword("claims")
        .WithDatabase("claims")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public ApiFactory Api { get; private set; } = null!;

    public ClaimsPlatform.Api.Infrastructure.AppDbContext NewDbContext() =>
        new(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<ClaimsPlatform.Api.Infrastructure.AppDbContext>()
            .UseNpgsql(ConnectionString, o => o.MigrationsHistoryTable("__EFMigrationsHistory", "public")).Options);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        Api = new ApiFactory(ConnectionString);
        Api.CreateClient().Dispose(); // starts the host, which applies migrations
    }

    public async Task DisposeAsync()
    {
        await Api.DisposeAsync();
        await _container.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Api";
}
