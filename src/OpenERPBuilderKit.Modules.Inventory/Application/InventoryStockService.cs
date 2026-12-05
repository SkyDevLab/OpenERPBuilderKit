using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenERPBuilderKit.Core.Persistence;
using OpenERPBuilderKit.Modules.Inventory.Domain;
using OpenERPBuilderKit.Modules.Inventory.Persistence;

namespace OpenERPBuilderKit.Modules.Inventory.Application;

internal sealed class InventoryStockService
{
    private const int MaxConcurrencyRetries = 8;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> RetryablePostgresUniqueConstraints = new(StringComparer.OrdinalIgnoreCase)
    {
        "IX_stock_balances_ProductId_WarehouseId",
        "IX_stock_balances_ProductId_WarehouseId_StorageLocationId",
        "IX_stock_operation_idempotencies_IdempotencyKey"
    };

    private readonly InventoryDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public InventoryStockService(InventoryDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<StockBalanceDto>> GetStockAsync(
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var balances = FilterBalances(_dbContext.StockBalances.AsNoTracking(), productId, warehouseId, locationId);

        var query = from b in balances
                    join p in _dbContext.Products.AsNoTracking() on b.ProductId equals p.Id
                    join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                    join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
                    from l in locs.DefaultIfEmpty()
                    orderby p.Sku, w.Code, l != null ? l.Code : null
                    select new StockBalanceDto(
                        b.Id,
                        b.ProductId,
                        p.Sku,
                        p.Name,
                        b.WarehouseId,
                        w.Code,
                        b.StorageLocationId,
                        l != null ? l.Code : null,
                        b.QuantityOnHand,
                        b.Version,
                        b.UpdatedAtUtc);

        var total = await balances.CountAsync(ct);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<StockBalanceDto>(items, page, pageSize, total);
    }

    public async Task<ProductStockSummaryDto?> GetProductStockAsync(Guid productId, CancellationToken ct)
    {
        var product = await _dbContext.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null)
        {
            return null;
        }

        var balancesQuery = _dbContext.StockBalances.AsNoTracking().Where(b => b.ProductId == productId);

        // PostgreSQL translates SumAsync(decimal) directly in SQL.
        // SQLite stores decimal as TEXT, so compute the sum in SQLite via REAL or load only scalar quantities if needed.
        decimal totalQuantity;
        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            totalQuantity = await balancesQuery.SumAsync(b => (decimal?)b.QuantityOnHand, ct) ?? 0m;
        }
        else
        {
            var quantities = await balancesQuery.Select(b => b.QuantityOnHand).ToListAsync(ct);
            totalQuantity = quantities.Sum();
        }

        var locations = await (from b in balancesQuery
                               join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                               join l in _dbContext.StorageLocations.AsNoTracking() on b.StorageLocationId equals l.Id into locs
                               from l in locs.DefaultIfEmpty()
                               orderby w.Code, l != null ? l.Code : null
                               select new StockBalanceDto(
                                   b.Id,
                                   b.ProductId,
                                   product.Sku,
                                   product.Name,
                                   b.WarehouseId,
                                   w.Code,
                                   b.StorageLocationId,
                                   l != null ? l.Code : null,
                                   b.QuantityOnHand,
                                   b.Version,
                                   b.UpdatedAtUtc))
            .ToListAsync(ct);

        return new ProductStockSummaryDto(product.Id, product.Sku, product.Name, totalQuantity, locations);
    }

    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId,
        StockMovementType? movementType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.StockMovements.AsNoTracking();

        if (productId.HasValue)
        {
            query = query.Where(m => m.ProductId == productId.Value);
        }

        if (warehouseId.HasValue)
        {
            query = query.Where(m => m.WarehouseId == warehouseId.Value);
        }

        if (locationId.HasValue)
        {
            query = query.Where(m => m.StorageLocationId == locationId.Value);
        }

        if (movementType.HasValue)
        {
            query = query.Where(m => m.MovementType == movementType.Value);
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(m => m.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(m => m.OccurredAtUtc <= toUtc.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(m => m.OccurredAtUtc)
            .ThenByDescending(m => m.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new StockMovementDto(
                m.Id,
                m.ProductId,
                m.WarehouseId,
                m.StorageLocationId,
                m.MovementType,
                m.Quantity,
                m.ReferenceNumber,
                m.Reason,
                m.TransferGroupId,
                m.ReversedMovementId,
                m.OccurredAtUtc,
                m.CreatedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<StockMovementDto>(items, page, pageSize, total);
    }

    public Task<(StockOperationResult Result, bool IsReplay)> RecordOpeningStockAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "OpeningBalance", StockMovementType.OpeningBalance, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordReceiptAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "Receipt", StockMovementType.Receipt, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordIssueAsync(
        string idempotencyKey,
        StockChangeRequest request,
        CancellationToken ct) =>
        RecordSingleMovementAsync(idempotencyKey, "Issue", StockMovementType.Issue, request, ct);

    public Task<(StockOperationResult Result, bool IsReplay)> RecordAdjustmentAsync(
        string idempotencyKey,
        StockAdjustmentRequest request,
        CancellationToken ct)
    {
        if (request.QuantityDelta == 0m)
        {
            throw new InventoryDomainException("Adjustment quantity delta must be non-zero.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InventoryDomainException("Reason is required for stock adjustments.");
        }

        var movementType = request.QuantityDelta > 0m
            ? StockMovementType.AdjustmentIn
            : StockMovementType.AdjustmentOut;

        var changeRequest = new StockChangeRequest(
            request.ProductId,
            request.WarehouseId,
            request.StorageLocationId,
            Math.Abs(request.QuantityDelta),
            request.ReferenceNumber,
            request.Reason,
            request.OccurredAtUtc);

        return RecordSingleMovementAsync(idempotencyKey, "Adjustment", movementType, changeRequest, ct);
    }

    public async Task<(TransferOperationResult Result, bool IsReplay)> TransferAsync(
        string idempotencyKey,
        TransferStockRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash("Transfer", request);

        if (request.SourceWarehouseId == request.DestinationWarehouseId
            && request.SourceStorageLocationId == request.DestinationStorageLocationId)
        {
            throw new InventoryDomainException("Source and destination warehouse/location must be different.");
        }

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<TransferOperationResult>(
                normalizedKey, "Transfer", requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(request.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(request.Quantity, precision);

            await ValidateWarehouseAndLocationAsync(request.SourceWarehouseId, request.SourceStorageLocationId, ct);
            await ValidateWarehouseAndLocationAsync(request.DestinationWarehouseId, request.DestinationStorageLocationId, ct);

            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var transferGroupId = Guid.NewGuid();

            var (sourceBalance, destBalance) = await GetOrCreateOrderedBalancesAsync(
                request.ProductId,
                (request.SourceWarehouseId, request.SourceStorageLocationId),
                (request.DestinationWarehouseId, request.DestinationStorageLocationId),
                ct);

            sourceBalance.ApplyDelta(-quantity);
            destBalance.ApplyDelta(quantity);

            var outbound = new StockMovement(
                request.ProductId,
                request.SourceWarehouseId,
                request.SourceStorageLocationId,
                StockMovementType.TransferOut,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt,
                transferGroupId);

            var inbound = new StockMovement(
                request.ProductId,
                request.DestinationWarehouseId,
                request.DestinationStorageLocationId,
                StockMovementType.TransferIn,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt,
                transferGroupId);

            _dbContext.StockMovements.AddRange(outbound, inbound);

            var result = new TransferOperationResult(
                transferGroupId,
                outbound.Id,
                inbound.Id,
                request.ProductId,
                quantity,
                sourceBalance.QuantityOnHand,
                destBalance.QuantityOnHand,
                occurredAt);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                "Transfer",
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    public async Task<(TransferOperationResult Result, bool IsReplay)> ReverseTransferAsync(
        Guid transferGroupId,
        string idempotencyKey,
        ReverseTransferRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash("TransferReversal", new { transferGroupId, request });

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new InventoryDomainException("Reason is required to reverse a transfer.");
        }

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<TransferOperationResult>(
                normalizedKey, "TransferReversal", requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var originalMovements = await _dbContext.StockMovements.AsNoTracking()
                .Where(m => m.TransferGroupId == transferGroupId)
                .ToListAsync(ct);

            var originalOut = originalMovements.FirstOrDefault(m => m.MovementType == StockMovementType.TransferOut);
            var originalIn = originalMovements.FirstOrDefault(m => m.MovementType == StockMovementType.TransferIn);

            if (originalOut is null || originalIn is null)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' was not found.",
                    InventoryErrorKind.NotFound);
            }

            if (originalOut.ReversedMovementId.HasValue || originalIn.ReversedMovementId.HasValue)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' is itself a reversal and cannot be reversed.",
                    InventoryErrorKind.Conflict);
            }

            var alreadyReversed = await _dbContext.StockMovements.AsNoTracking()
                .AnyAsync(m => m.ReversedMovementId == originalOut.Id, ct);
            if (alreadyReversed)
            {
                throw new InventoryDomainException(
                    $"Transfer '{transferGroupId}' has already been reversed.",
                    InventoryErrorKind.Conflict);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(originalOut.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(originalOut.Quantity, precision);

            await ValidateWarehouseAndLocationAsync(originalIn.WarehouseId, originalIn.StorageLocationId, ct);
            await ValidateWarehouseAndLocationAsync(originalOut.WarehouseId, originalOut.StorageLocationId, ct);

            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var reversalGroupId = Guid.NewGuid();

            var (reverseSourceBalance, reverseDestBalance) = await GetOrCreateOrderedBalancesAsync(
                originalOut.ProductId,
                (originalIn.WarehouseId, originalIn.StorageLocationId),
                (originalOut.WarehouseId, originalOut.StorageLocationId),
                ct);

            reverseSourceBalance.ApplyDelta(-quantity);
            reverseDestBalance.ApplyDelta(quantity);

            var reversalOut = new StockMovement(
                originalOut.ProductId,
                originalIn.WarehouseId,
                originalIn.StorageLocationId,
                StockMovementType.TransferOut,
                quantity,
                request.ReferenceNumber ?? originalOut.ReferenceNumber,
                request.Reason,
                occurredAt,
                reversalGroupId,
                originalOut.Id);

            var reversalIn = new StockMovement(
                originalOut.ProductId,
                originalOut.WarehouseId,
                originalOut.StorageLocationId,
                StockMovementType.TransferIn,
                quantity,
                request.ReferenceNumber ?? originalIn.ReferenceNumber,
                request.Reason,
                occurredAt,
                reversalGroupId,
                originalIn.Id);

            _dbContext.StockMovements.AddRange(reversalOut, reversalIn);

            var result = new TransferOperationResult(
                reversalGroupId,
                reversalOut.Id,
                reversalIn.Id,
                originalOut.ProductId,
                quantity,
                reverseSourceBalance.QuantityOnHand,
                reverseDestBalance.QuantityOnHand,
                occurredAt);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                "TransferReversal",
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    public async Task<IReadOnlyList<StockReconciliationItemDto>> ReconcileBalancesAsync(
        Guid? productId,
        CancellationToken ct)
    {
        var balancesQuery = _dbContext.StockBalances.AsNoTracking();
        var movementsQuery = _dbContext.StockMovements.AsNoTracking();

        if (productId.HasValue)
        {
            balancesQuery = balancesQuery.Where(b => b.ProductId == productId.Value);
            movementsQuery = movementsQuery.Where(m => m.ProductId == productId.Value);
        }

        var balances = await balancesQuery.ToListAsync(ct);
        var movements = await movementsQuery.ToListAsync(ct);

        var ledgerByKey = movements
            .GroupBy(m => (m.ProductId, m.WarehouseId, m.StorageLocationId))
            .ToDictionary(
                g => g.Key,
                g => g.Sum(m => m.MovementType.ToSignedQuantity(m.Quantity)));

        var allKeys = balances
            .Select(b => (b.ProductId, b.WarehouseId, b.StorageLocationId))
            .Union(ledgerByKey.Keys)
            .Distinct()
            .ToList();

        var balanceByKey = balances.ToDictionary(
            b => (b.ProductId, b.WarehouseId, b.StorageLocationId),
            b => b.QuantityOnHand);

        return allKeys
            .Select(key =>
            {
                var persisted = balanceByKey.GetValueOrDefault(key, 0m);
                var ledger = ledgerByKey.GetValueOrDefault(key, 0m);
                return new StockReconciliationItemDto(
                    key.ProductId,
                    key.WarehouseId,
                    key.StorageLocationId,
                    persisted,
                    ledger,
                    persisted == ledger);
            })
            .ToList();
    }

    private static IQueryable<StockBalance> FilterBalances(
        IQueryable<StockBalance> query,
        Guid? productId,
        Guid? warehouseId,
        Guid? locationId)
    {
        if (productId.HasValue)
        {
            query = query.Where(b => b.ProductId == productId.Value);
        }

        if (warehouseId.HasValue)
        {
            query = query.Where(b => b.WarehouseId == warehouseId.Value);
        }

        if (locationId.HasValue)
        {
            query = query.Where(b => b.StorageLocationId == locationId.Value);
        }

        return query;
    }

    private async Task<(StockOperationResult Result, bool IsReplay)> RecordSingleMovementAsync(
        string idempotencyKey,
        string operationType,
        StockMovementType movementType,
        StockChangeRequest request,
        CancellationToken ct)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestHash = ComputeRequestHash(operationType, request);

        return await ExecuteWithConcurrencyRetryAsync(async () =>
        {
            var replay = await TryGetIdempotentReplayAsync<StockOperationResult>(
                normalizedKey, operationType, requestHash, ct);
            if (replay is not null)
            {
                return (replay, true);
            }

            var precision = await ValidateProductAndGetPrecisionAsync(request.ProductId, ct);
            var quantity = QuantityPrecisionValidator.ValidatePositive(request.Quantity, precision);
            await ValidateWarehouseAndLocationAsync(request.WarehouseId, request.StorageLocationId, ct);

            var balance = await GetOrCreateBalanceAsync(
                request.ProductId, request.WarehouseId, request.StorageLocationId, ct);

            var signedDelta = movementType.ToSignedQuantity(quantity);
            balance.ApplyDelta(signedDelta);

            var occurredAt = request.OccurredAtUtc ?? _timeProvider.GetUtcNow();
            var movement = new StockMovement(
                request.ProductId,
                request.WarehouseId,
                request.StorageLocationId,
                movementType,
                quantity,
                request.ReferenceNumber,
                request.Reason,
                occurredAt);

            _dbContext.StockMovements.Add(movement);

            var result = new StockOperationResult(
                movement.Id,
                request.ProductId,
                request.WarehouseId,
                request.StorageLocationId,
                movementType,
                quantity,
                balance.QuantityOnHand,
                occurredAt);

            _dbContext.IdempotencyRecords.Add(new StockOperationIdempotency(
                normalizedKey,
                operationType,
                requestHash,
                201,
                JsonSerializer.Serialize(result, JsonOptions)));

            await _dbContext.SaveChangesAsync(ct);
            return (result, false);
        }, ct);
    }

    private async Task<T?> TryGetIdempotentReplayAsync<T>(
        string idempotencyKey,
        string operationType,
        string requestHash,
        CancellationToken ct)
        where T : class
    {
        var existing = await _dbContext.IdempotencyRecords.AsNoTracking()
            .FirstOrDefaultAsync(i => i.IdempotencyKey == idempotencyKey, ct);

        if (existing is null)
        {
            return null;
        }

        if (!string.Equals(existing.OperationType, operationType, StringComparison.Ordinal)
            || !string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new InventoryDomainException(
                $"Idempotency-Key '{idempotencyKey}' was already used with a different request payload.",
                InventoryErrorKind.Conflict);
        }

        return JsonSerializer.Deserialize<T>(existing.ResponsePayloadJson, JsonOptions);
    }

    private async Task<T> ExecuteWithConcurrencyRetryAsync<T>(
        Func<Task<T>> action,
        CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                var result = await action();
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception ex) when (attempt < MaxConcurrencyRetries && IsRetryableStockConcurrency(ex))
            {
                // Always roll back the failed/aborted transaction before clearing tracker and retrying in a fresh transaction.
                await transaction.RollbackAsync(ct);
                var delayMs = (15 * attempt) + Random.Shared.Next(5, 25);
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), ct);
            }
        }

        throw new InventoryDomainException(
            "The stock operation conflicted with concurrent updates. Please retry.",
            InventoryErrorKind.Conflict);
    }

    internal static bool IsRetryableStockConcurrency(Exception ex)
    {
        if (ex is DbUpdateConcurrencyException)
        {
            return true;
        }

        if (ex is DbUpdateException dbEx)
        {
            if (dbEx.InnerException is PostgresException pgEx)
            {
                return pgEx.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                    || (pgEx.SqlState == PostgresErrorCodes.UniqueViolation
                        && pgEx.ConstraintName is not null
                        && RetryablePostgresUniqueConstraints.Contains(pgEx.ConstraintName));
            }

            if (dbEx.InnerException is SqliteException sqliteInner)
            {
                return IsRetryableSqliteException(sqliteInner);
            }
        }

        if (ex is PostgresException directPg)
        {
            return directPg.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected;
        }

        if (ex is SqliteException directSqlite)
        {
            return IsRetryableSqliteException(directSqlite);
        }

        return false;
    }

    private static bool IsRetryableSqliteException(SqliteException sqliteEx)
    {
        // SQLITE_BUSY (5) or SQLITE_LOCKED (6)
        if (sqliteEx.SqliteErrorCode is 5 or 6)
        {
            return true;
        }

        // SQLITE_CONSTRAINT (19) with extended SQLITE_CONSTRAINT_UNIQUE (2067) or SQLITE_CONSTRAINT_PRIMARYKEY (1555)
        // Only retry if the unique conflict is on stock_balances or stock_operation_idempotencies.
        if (sqliteEx.SqliteErrorCode == 19 && sqliteEx.SqliteExtendedErrorCode is 2067 or 1555)
        {
            return sqliteEx.Message.Contains("inventory_stock_balances.", StringComparison.Ordinal)
                || sqliteEx.Message.Contains("inventory_stock_operation_idempotencies.", StringComparison.Ordinal);
        }

        return false;
    }

    private async Task<int> ValidateProductAndGetPrecisionAsync(Guid productId, CancellationToken ct)
    {
        var product = await _dbContext.Products.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new InventoryDomainException($"Product '{productId}' was not found.", InventoryErrorKind.NotFound);

        if (!product.IsActive)
        {
            throw new InventoryDomainException($"Product '{product.Sku}' is inactive.");
        }

        var unit = await _dbContext.UnitsOfMeasure.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == product.UnitOfMeasureId, ct)
            ?? throw new InventoryDomainException(
                $"Unit of measure '{product.UnitOfMeasureId}' was not found.",
                InventoryErrorKind.NotFound);

        if (!unit.IsActive)
        {
            throw new InventoryDomainException($"Unit of measure '{unit.Abbreviation}' is inactive.");
        }

        return unit.Precision;
    }

    private async Task ValidateWarehouseAndLocationAsync(
        Guid warehouseId,
        Guid? locationId,
        CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
            ?? throw new InventoryDomainException($"Warehouse '{warehouseId}' was not found.", InventoryErrorKind.NotFound);

        if (!warehouse.IsActive)
        {
            throw new InventoryDomainException($"Warehouse '{warehouse.Code}' is inactive.");
        }

        if (!locationId.HasValue)
        {
            return;
        }

        var location = await _dbContext.StorageLocations.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == locationId.Value, ct)
            ?? throw new InventoryDomainException(
                $"Storage location '{locationId.Value}' was not found.",
                InventoryErrorKind.NotFound);

        if (location.WarehouseId != warehouseId)
        {
            throw new InventoryDomainException(
                $"Storage location '{location.Code}' does not belong to warehouse '{warehouse.Code}'.");
        }

        if (!location.IsActive)
        {
            throw new InventoryDomainException($"Storage location '{location.Code}' is inactive.");
        }
    }

    private async Task<(StockBalance First, StockBalance Second)> GetOrCreateOrderedBalancesAsync(
        Guid productId,
        (Guid WarehouseId, Guid? LocationId) source,
        (Guid WarehouseId, Guid? LocationId) destination,
        CancellationToken ct)
    {
        var sourceFirst = CompareLocations(source, destination) <= 0;

        if (sourceFirst)
        {
            var s = await GetOrCreateBalanceAsync(productId, source.WarehouseId, source.LocationId, ct);
            var d = await GetOrCreateBalanceAsync(productId, destination.WarehouseId, destination.LocationId, ct);
            return (s, d);
        }

        var dFirst = await GetOrCreateBalanceAsync(productId, destination.WarehouseId, destination.LocationId, ct);
        var sSecond = await GetOrCreateBalanceAsync(productId, source.WarehouseId, source.LocationId, ct);
        return (sSecond, dFirst);
    }

    private static int CompareLocations((Guid WarehouseId, Guid? LocationId) a, (Guid WarehouseId, Guid? LocationId) b)
    {
        var warehouseComparison = a.WarehouseId.CompareTo(b.WarehouseId);
        if (warehouseComparison != 0)
        {
            return warehouseComparison;
        }

        return (a.LocationId ?? Guid.Empty).CompareTo(b.LocationId ?? Guid.Empty);
    }

    private async Task<StockBalance> GetOrCreateBalanceAsync(
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        CancellationToken ct)
    {
        var balance = await _dbContext.StockBalances.FirstOrDefaultAsync(
            b => b.ProductId == productId
                && b.WarehouseId == warehouseId
                && b.StorageLocationId == storageLocationId,
            ct);

        if (balance is not null)
        {
            return balance;
        }

        balance = new StockBalance(productId, warehouseId, storageLocationId);
        _dbContext.StockBalances.Add(balance);
        return balance;
    }

    private static string NormalizeIdempotencyKey(string idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InventoryDomainException("Idempotency-Key header is required for stock-changing operations.");
        }

        var trimmed = idempotencyKey.Trim();
        if (trimmed.Length > 128)
        {
            throw new InventoryDomainException("Idempotency-Key must not exceed 128 characters.");
        }

        return trimmed;
    }

    private static string ComputeRequestHash(string operationType, object payload)
    {
        var json = JsonSerializer.Serialize(new { operationType, payload }, JsonOptions);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }
}
