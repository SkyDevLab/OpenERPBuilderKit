using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenERPBuilderKit.Infrastructure.Modules;
using OpenERPBuilderKit.Infrastructure.Persistence;
using OpenERPBuilderKit.Infrastructure.Security;
using OpenERPBuilderKit.Modules.Inventory;
using OpenERPBuilderKit.Modules.Inventory.Application;
using OpenERPBuilderKit.Modules.Inventory.Persistence;

namespace OpenERPBuilderKit.Tests.Integration.Postgres;

public sealed class PostgresInventoryTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresInventoryTests(PostgresDatabaseFixture database) => _database = database;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_database.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _database.ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<InventoryModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task PostgresMigrations_ApplyIntoInventorySchema_AndModelIsConsistent()
    {
        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        Assert.IsType<PostgresInventoryDbContext>(db);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());

        await using var conn = new NpgsqlConnection(_database.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'inventory' AND table_name = 'stock_movements'",
            conn);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(1L, count);
    }

    [PostgresFact]
    public async Task PostgresStockEngine_SupportsAtomicTransfersAndReconciliation()
    {
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
        var stock = scope.ServiceProvider.GetRequiredService<InventoryStockService>();

        var cat = await catalog.CreateCategoryAsync(new CreateCategoryRequest("PG-Cat", null, null), CancellationToken.None);
        var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", "ea", 0), CancellationToken.None);
        var prod = await catalog.CreateProductAsync(new CreateProductRequest("PG-SKU-1", "PG Item", null, cat.Id, unit.Id), CancellationToken.None);
        var wh1 = await catalog.CreateWarehouseAsync(new CreateWarehouseRequest("PG-W1", "WH 1", null, null), CancellationToken.None);
        var wh2 = await catalog.CreateWarehouseAsync(new CreateWarehouseRequest("PG-W2", "WH 2", null, null), CancellationToken.None);

        await stock.RecordOpeningStockAsync(
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(prod.Id, wh1.Id, null, 40m, "OPEN", "PG test", null),
            CancellationToken.None);

        var (transfer, _) = await stock.TransferAsync(
            Guid.NewGuid().ToString("N"),
            new TransferStockRequest(prod.Id, wh1.Id, null, wh2.Id, null, 15m, "TR-PG", "Move", null),
            CancellationToken.None);

        Assert.Equal(25m, transfer.SourceBalanceOnHand);
        Assert.Equal(15m, transfer.DestinationBalanceOnHand);

        var reconciliation = await stock.ReconcileBalancesAsync(prod.Id, CancellationToken.None);
        Assert.Equal(2, reconciliation.Count);
        Assert.All(reconciliation, r => Assert.True(r.IsConsistent));
    }

    [PostgresFact]
    public async Task PostgresStockEngine_HandlesConcurrentFirstTimeBalancesAndIdempotency()
    {
        Guid prodId;
        Guid whId;

        await using (var setupScope = _services!.CreateAsyncScope())
        {
            var catalog = setupScope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
            var cat = await catalog.CreateCategoryAsync(new CreateCategoryRequest("PG-Conc-Cat", null, null), CancellationToken.None);
            var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"ea{Guid.NewGuid():N}"[..8], 2), CancellationToken.None);
            var prod = await catalog.CreateProductAsync(new CreateProductRequest($"PG-CONC-{Guid.NewGuid():N}"[..16], "PG Conc", null, cat.Id, unit.Id), CancellationToken.None);
            var wh = await catalog.CreateWarehouseAsync(new CreateWarehouseRequest($"PGW-{Guid.NewGuid():N}"[..12], "PG WH", null, null), CancellationToken.None);
            prodId = prod.Id;
            whId = wh.Id;
        }

        // Concurrent first-time receipts on separate DI scopes (separate Npgsql connections)
        var receiptTasks = Enumerable.Range(0, 6).Select(async i =>
        {
            await using var scope = _services!.CreateAsyncScope();
            var stock = scope.ServiceProvider.GetRequiredService<InventoryStockService>();
            return await stock.RecordReceiptAsync(
                Guid.NewGuid().ToString("N"),
                new StockChangeRequest(prodId, whId, null, 10m, $"PG-REC-{i}", "Concurrent", null),
                CancellationToken.None);
        });

        await Task.WhenAll(receiptTasks);

        // Concurrent identical Idempotency-Key
        var sharedKey = $"pg-idem-{Guid.NewGuid():N}";
        var samePayload = new StockChangeRequest(prodId, whId, null, 5m, "PG-SAME", "Idempotent", null);
        var idemTasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var scope = _services!.CreateAsyncScope();
            var stock = scope.ServiceProvider.GetRequiredService<InventoryStockService>();
            return await stock.RecordReceiptAsync(sharedKey, samePayload, CancellationToken.None);
        });

        var idemResults = await Task.WhenAll(idemTasks);
        Assert.Single(idemResults.Select(r => r.Result.MovementId).Distinct());

        await using var verifyScope = _services!.CreateAsyncScope();
        var verifyStock = verifyScope.ServiceProvider.GetRequiredService<InventoryStockService>();
        var summary = await verifyStock.GetProductStockAsync(prodId, CancellationToken.None);
        Assert.Equal(65m, summary!.TotalQuantityOnHand);

        var reconciliation = await verifyStock.ReconcileBalancesAsync(prodId, CancellationToken.None);
        Assert.Single(reconciliation);
        Assert.True(reconciliation[0].IsConsistent);
    }
}
