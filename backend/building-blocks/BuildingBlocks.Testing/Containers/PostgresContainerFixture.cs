using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace BuildingBlocks.Testing.Containers;

/// <summary>
/// One PostgreSQL container per test assembly; every test class gets its own fresh database via
/// <see cref="CreateDatabaseAsync"/>, so tests never share data.
/// Set TESTCONTAINERS_REUSE_ENABLE=true locally to keep the container between runs (much faster on a slow laptop).
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    private const string Image = "postgres:18"; // same image as Docker Compose, so layers are shared

    private readonly PostgreSqlContainer _container;

    public PostgresContainerFixture()
    {
        var builder = new PostgreSqlBuilder(Image);
        if (string.Equals(Environment.GetEnvironmentVariable("TESTCONTAINERS_REUSE_ENABLE"), "true", StringComparison.OrdinalIgnoreCase))
        {
            builder = builder.WithReuse(true).WithLabel("ecommerce.testcontainers", "postgres");
        }

        _container = builder.Build();
    }

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates an empty database with a unique name and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(string prefix = "test")
    {
        var name = $"{prefix}_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }
}
