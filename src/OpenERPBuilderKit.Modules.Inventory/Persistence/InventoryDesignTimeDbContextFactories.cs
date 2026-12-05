using Microsoft.EntityFrameworkCore;
using OpenERPBuilderKit.Core.Persistence;
using OpenERPBuilderKit.Infrastructure.Persistence;

namespace OpenERPBuilderKit.Modules.Inventory.Persistence;

internal sealed class SqliteInventoryDbContextFactory : ModuleDesignTimeDbContextFactory<SqliteInventoryDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.Sqlite;

    protected override string Schema => InventoryDbContext.SchemaName;

    protected override SqliteInventoryDbContext CreateContext(DbContextOptions<SqliteInventoryDbContext> options) =>
        new(options);
}

internal sealed class PostgresInventoryDbContextFactory : ModuleDesignTimeDbContextFactory<PostgresInventoryDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => InventoryDbContext.SchemaName;

    protected override PostgresInventoryDbContext CreateContext(DbContextOptions<PostgresInventoryDbContext> options) =>
        new(options);
}
