using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using OpenERPBuilderKit.Core.Persistence;
using OpenERPBuilderKit.Infrastructure.Persistence;
using OpenERPBuilderKit.Modules.Identity.Domain;
using OpenERPBuilderKit.Modules.Identity.Persistence;

namespace OpenERPBuilderKit.Tests.Unit;

/// <summary>
/// Verifies module model conventions and that committed migrations match the current model for both providers.
/// No database connection is opened.
/// </summary>
public sealed class ModuleModelTests
{
    internal static IdentityDbContext CreateContext(DatabaseProvider provider)
    {
        if (provider == DatabaseProvider.Sqlite)
        {
            var sqlite = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
            ModuleDbContextOptions.Configure(sqlite, provider, "Data Source=:memory:", IdentityDbContext.SchemaName);
            return new SqliteIdentityDbContext(sqlite.Options);
        }

        var postgres = new DbContextOptionsBuilder<PostgresIdentityDbContext>();
        ModuleDbContextOptions.Configure(postgres, provider, "Host=localhost;Database=unused", IdentityDbContext.SchemaName);
        return new PostgresIdentityDbContext(postgres.Options);
    }

    [Theory]
    [InlineData(DatabaseProvider.Sqlite)]
    [InlineData(DatabaseProvider.PostgreSQL)]
    public void CommittedMigrations_MatchCurrentModel(DatabaseProvider provider)
    {
        using var context = CreateContext(provider);

        Assert.NotEmpty(context.Database.GetMigrations());
        Assert.False(
            context.Database.HasPendingModelChanges(),
            $"The {provider} Identity model has changes not captured in a migration. Add a migration for this provider.");
    }

    [Fact]
    public void PostgresModel_MapsTablesIntoModuleSchema()
    {
        using var context = CreateContext(DatabaseProvider.PostgreSQL);
        var entity = context.Model.FindEntityType(typeof(UserAccount))!;

        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal("users", entity.GetTableName());
        Assert.Equal("timestamp with time zone", entity.FindProperty(nameof(UserAccount.CreatedAtUtc))!.GetColumnType());
    }

    [Fact]
    public void SqliteModel_PrefixesTablesAndStoresDateTimeOffsetAsUtcTicks()
    {
        using var context = CreateContext(DatabaseProvider.Sqlite);
        var entity = context.Model.FindEntityType(typeof(UserAccount))!;

        Assert.Null(entity.GetSchema());
        Assert.Equal("identity_users", entity.GetTableName());

        foreach (var name in new[] { nameof(UserAccount.CreatedAtUtc), nameof(UserAccount.UpdatedAtUtc) })
        {
            var property = entity.FindProperty(name)!;
            Assert.IsType<UtcTicksDateTimeOffsetConverter>(property.GetTypeMapping().Converter);
            Assert.Equal("INTEGER", property.GetColumnType());
        }

        var index = Assert.Single(entity.GetIndexes());
        Assert.Equal("IX_identity_users_NormalizedEmail", index.GetDatabaseName());
    }

    [Fact]
    public void UtcTicksConverter_RoundTripsAsUtc()
    {
        var converter = new UtcTicksDateTimeOffsetConverter();
        var local = new DateTimeOffset(2026, 3, 1, 10, 30, 0, TimeSpan.FromHours(-7));

        var stored = (long)converter.ConvertToProvider(local)!;
        var restored = (DateTimeOffset)converter.ConvertFromProvider(stored)!;

        Assert.Equal(local.UtcTicks, stored);
        Assert.Equal(local, restored);
        Assert.Equal(TimeSpan.Zero, restored.Offset);
    }

    [Fact]
    public void ModuleDbContext_RejectsEntitiesFromOtherAssemblies()
    {
        var options = new DbContextOptionsBuilder<ForeignEntityContext>();
        ModuleDbContextOptions.Configure(options, DatabaseProvider.Sqlite, "Data Source=:memory:", "foreign");
        using var context = new ForeignEntityContext(options.Options);

        var ex = Assert.Throws<InvalidOperationException>(() => context.Model);
        Assert.Contains(nameof(UserAccount), ex.Message);
    }

    private sealed class ForeignEntityContext(DbContextOptions<ForeignEntityContext> options) : ModuleDbContext(options)
    {
        public override string Schema => "foreign";

        protected override void ConfigureModel(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<UserAccount>().HasKey(u => u.Id);
    }
}
