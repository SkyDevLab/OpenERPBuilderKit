using Microsoft.EntityFrameworkCore;
using OpenERPBuilderKit.Core.Persistence;
using OpenERPBuilderKit.Infrastructure.Persistence;
using OpenERPBuilderKit.Modules.Inventory.Domain;

namespace OpenERPBuilderKit.Modules.Inventory.Persistence;

/// <summary>
/// Inventory module-owned DbContext. Internal so other modules cannot reach Inventory tables directly.
/// Tables: PostgreSQL schema <c>inventory</c>; SQLite prefix <c>inventory_</c>.
/// </summary>
internal abstract class InventoryDbContext : ModuleDbContext
{
    public const string SchemaName = "inventory";

    protected InventoryDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductCategory> Categories => Set<ProductCategory>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockOperationIdempotency> IdempotencyRecords => Set<StockOperationIdempotency>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(InventoryDbContext).Assembly,
            type => type.Namespace == typeof(InventoryDbContext).Namespace);

        if (Provider == DatabaseProvider.Sqlite)
        {
            // SQLite stores decimal as TEXT; cast to REAL in CHECK constraints so negative decimal strings cannot bypass them.
            modelBuilder.Entity<StockMovement>().ToTable(t =>
                t.HasCheckConstraint(
                    "CK_stock_movements_quantity_positive",
                    "CAST(\"Quantity\" AS REAL) > 0"));

            modelBuilder.Entity<StockBalance>().ToTable(t =>
                t.HasCheckConstraint(
                    "CK_stock_balances_quantity_non_negative",
                    "CAST(\"QuantityOnHand\" AS REAL) >= 0"));
        }
    }
}

/// <summary>
/// SQLite Inventory context; owns migrations in <c>Persistence/Migrations/Sqlite</c>.
/// </summary>
internal sealed class SqliteInventoryDbContext : InventoryDbContext
{
    public SqliteInventoryDbContext(DbContextOptions<SqliteInventoryDbContext> options)
        : base(options)
    {
    }
}

/// <summary>
/// PostgreSQL Inventory context; owns migrations in <c>Persistence/Migrations/Postgres</c>.
/// </summary>
internal sealed class PostgresInventoryDbContext : InventoryDbContext
{
    public PostgresInventoryDbContext(DbContextOptions<PostgresInventoryDbContext> options)
        : base(options)
    {
    }
}
