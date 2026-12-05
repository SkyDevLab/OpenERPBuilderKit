using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenERPBuilderKit.Core.Persistence;

namespace OpenERPBuilderKit.Infrastructure.Persistence;

/// <summary>
/// Registers shared database infrastructure and module-owned DbContexts for SQLite or PostgreSQL.
/// </summary>
public static class DatabaseServiceCollectionExtensions
{
    /// <summary>
    /// Validates database configuration (fail fast) and registers shared persistence services:
    /// options, audit interceptor, and the module database migrator.
    /// </summary>
    public static IServiceCollection AddDatabaseInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Throws during service registration, i.e. before the host starts.
        DatabaseOptions.FromConfiguration(configuration);

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName));

        AddSharedPersistenceServices(services);

        return services;
    }

    /// <summary>
    /// Registers a module-owned DbContext. <typeparamref name="TContext"/> is resolvable from DI and maps to the
    /// provider-specific context selected by <c>Database:Provider</c>.
    /// </summary>
    /// <param name="schema">Module schema (PostgreSQL) / table prefix (SQLite); must equal <see cref="ModuleDbContext.Schema"/>.</param>
    public static IServiceCollection AddModuleDbContext<TContext, TSqliteContext, TPostgresContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema)
        where TContext : ModuleDbContext
        where TSqliteContext : TContext
        where TPostgresContext : TContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        if (services.Any(d => d.ServiceType == typeof(ModuleDbContextRegistration)
                && d.ImplementationInstance is ModuleDbContextRegistration r
                && string.Equals(r.Schema, schema, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"A module DbContext for schema '{schema}' is already registered.");
        }

        // Fail fast on missing configuration; the effective values are read again from IOptions when the
        // context is resolved so late configuration sources (test hosts, secrets) are honoured.
        DatabaseOptions.FromConfiguration(configuration);
        AddSharedPersistenceServices(services);
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName));

        services.AddDbContext<TSqliteContext>((sp, db) => Configure(sp, db, DatabaseProvider.Sqlite, schema));
        services.AddDbContext<TPostgresContext>((sp, db) => Configure(sp, db, DatabaseProvider.PostgreSQL, schema));
        services.AddScoped<TContext>(sp => GetOptions(sp).Provider switch
        {
            DatabaseProvider.Sqlite => sp.GetRequiredService<TSqliteContext>(),
            DatabaseProvider.PostgreSQL => sp.GetRequiredService<TPostgresContext>(),
            var provider => throw new InvalidOperationException($"Unsupported database provider: '{provider}'.")
        });

        services.AddSingleton(new ModuleDbContextRegistration(schema, typeof(TContext)));

        return services;
    }

    private static DatabaseOptions GetOptions(IServiceProvider serviceProvider)
    {
        var options = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        options.Validate();
        return options;
    }

    private static void Configure(
        IServiceProvider serviceProvider,
        DbContextOptionsBuilder builder,
        DatabaseProvider contextProvider,
        string schema)
    {
        var options = GetOptions(serviceProvider);
        if (options.Provider != contextProvider)
        {
            throw new InvalidOperationException(
                $"The {contextProvider} module context was requested but Database:Provider is '{options.Provider}'.");
        }

        ModuleDbContextOptions.Configure(builder, options.Provider, options.ConnectionString, schema);
        builder.AddInterceptors(serviceProvider.GetRequiredService<AuditTimestampsInterceptor>());
    }
    private static void AddSharedPersistenceServices(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<AuditTimestampsInterceptor>();
        services.TryAddScoped<ModuleDatabaseMigrator>();
    }
}
