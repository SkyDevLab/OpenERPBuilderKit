using OpenERPBuilderKit.Modules.Inventory.Domain;

namespace OpenERPBuilderKit.Modules.Inventory.Application;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record CategoryDto(
    Guid Id,
    string Name,
    string? Description,
    Guid? ParentCategoryId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateCategoryRequest(string Name, string? Description, Guid? ParentCategoryId);

public sealed record UpdateCategoryRequest(string Name, string? Description, Guid? ParentCategoryId);

public sealed record UnitOfMeasureDto(
    Guid Id,
    string Name,
    string Abbreviation,
    int Precision,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateUnitOfMeasureRequest(string Name, string Abbreviation, int Precision);

public sealed record UpdateUnitOfMeasureRequest(string Name, string Abbreviation, int Precision);

public sealed record ProductDto(
    Guid Id,
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateProductRequest(
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId);

public sealed record UpdateProductRequest(
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId);

public sealed record WarehouseDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string? Address,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateWarehouseRequest(string Code, string Name, string? Description, string? Address);

public sealed record UpdateWarehouseRequest(string Code, string Name, string? Description, string? Address);

public sealed record StorageLocationDto(
    Guid Id,
    Guid WarehouseId,
    string Code,
    string Name,
    Guid? ParentLocationId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateStorageLocationRequest(string Code, string Name, Guid? ParentLocationId);

public sealed record UpdateStorageLocationRequest(string Code, string Name, Guid? ParentLocationId);

public sealed record StockBalanceDto(
    Guid Id,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    decimal QuantityOnHand,
    long Version,
    DateTimeOffset? UpdatedAtUtc);

public sealed record ProductStockSummaryDto(
    Guid ProductId,
    string ProductSku,
    string ProductName,
    decimal TotalQuantityOnHand,
    IReadOnlyList<StockBalanceDto> Locations);

public sealed record StockMovementDto(
    Guid Id,
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    StockMovementType MovementType,
    decimal Quantity,
    string? ReferenceNumber,
    string? Reason,
    Guid? TransferGroupId,
    Guid? ReversedMovementId,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record StockChangeRequest(
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal Quantity,
    string? ReferenceNumber,
    string? Reason,
    DateTimeOffset? OccurredAtUtc);

public sealed record StockAdjustmentRequest(
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal QuantityDelta,
    string Reason,
    string? ReferenceNumber,
    DateTimeOffset? OccurredAtUtc);

public sealed record TransferStockRequest(
    Guid ProductId,
    Guid SourceWarehouseId,
    Guid? SourceStorageLocationId,
    Guid DestinationWarehouseId,
    Guid? DestinationStorageLocationId,
    decimal Quantity,
    string? ReferenceNumber,
    string? Reason,
    DateTimeOffset? OccurredAtUtc);

public sealed record ReverseTransferRequest(
    string Reason,
    string? ReferenceNumber,
    DateTimeOffset? OccurredAtUtc);

public sealed record StockOperationResult(
    Guid MovementId,
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    StockMovementType MovementType,
    decimal Quantity,
    decimal BalanceOnHand,
    DateTimeOffset OccurredAtUtc);

public sealed record TransferOperationResult(
    Guid TransferGroupId,
    Guid OutboundMovementId,
    Guid InboundMovementId,
    Guid ProductId,
    decimal Quantity,
    decimal SourceBalanceOnHand,
    decimal DestinationBalanceOnHand,
    DateTimeOffset OccurredAtUtc);

public sealed record StockReconciliationItemDto(
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal PersistedBalance,
    decimal LedgerBalance,
    bool IsConsistent);
