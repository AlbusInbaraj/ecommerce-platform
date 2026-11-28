using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildingBlocks.Infrastructure.Persistence;

public static class PostgresServiceCollectionExtensions
{
    /// <summary>
    /// Registers a service's DbContext on PostgreSQL with the repo conventions:
    /// snake_case names, migrations history in the service's own schema, audit timestamps.
    /// Connection string name: "Default".
    /// </summary>
    public static IServiceCollection AddServiceDbContext<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema)
        where TContext : DbContext
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<AuditingInterceptor>();

        services.AddDbContext<TContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditingInterceptor>()));

        return services;
    }
}
