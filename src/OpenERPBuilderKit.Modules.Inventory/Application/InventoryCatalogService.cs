using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenERPBuilderKit.Modules.Inventory.Domain;
using OpenERPBuilderKit.Modules.Inventory.Persistence;

namespace OpenERPBuilderKit.Modules.Inventory.Application;

internal sealed class InventoryCatalogService
{
    private readonly InventoryDbContext _dbContext;

    public InventoryCatalogService(InventoryDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ---- Categories ----

    public async Task<PagedResult<CategoryDto>> GetCategoriesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Categories.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(c => c.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return new PagedResult<CategoryDto>(items, page, pageSize, total);
    }

    public async Task<CategoryDto?> GetCategoryByIdAsync(Guid id, CancellationToken ct)
    {
        var category = await _dbContext.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        return category is null ? null : ToDto(category);
    }

    public async Task<CategoryDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct)
    {
        if (request.ParentCategoryId.HasValue)
        {
            await EnsureActiveCategoryExistsAsync(request.ParentCategoryId.Value, ct);
        }

        var category = new ProductCategory(request.Name, request.Description, request.ParentCategoryId);
        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(ct);

        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct)
    {
        var category = await _dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new InventoryDomainException($"Category '{id}' was not found.", InventoryErrorKind.NotFound);

        if (request.ParentCategoryId.HasValue)
        {
            await EnsureActiveCategoryExistsAsync(request.ParentCategoryId.Value, ct);
            await EnsureNoCategoryCycleAsync(id, request.ParentCategoryId.Value, ct);
        }

        category.Update(request.Name, request.Description, request.ParentCategoryId);
        await _dbContext.SaveChangesAsync(ct);

        return ToDto(category);
    }

    public async Task DeactivateCategoryAsync(Guid id, CancellationToken ct)
    {
        var category = await _dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new InventoryDomainException($"Category '{id}' was not found.", InventoryErrorKind.NotFound);

        category.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Units of Measure ----

    public async Task<PagedResult<UnitOfMeasureDto>> GetUnitsAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.UnitsOfMeasure.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(u => u.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => ToDto(u))
            .ToListAsync(ct);

        return new PagedResult<UnitOfMeasureDto>(items, page, pageSize, total);
    }

    public async Task<UnitOfMeasureDto?> GetUnitByIdAsync(Guid id, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        return unit is null ? null : ToDto(unit);
    }

    public async Task<UnitOfMeasureDto> CreateUnitAsync(CreateUnitOfMeasureRequest request, CancellationToken ct)
    {
        var unit = new UnitOfMeasure(request.Name, request.Abbreviation, request.Precision);

        var exists = await _dbContext.UnitsOfMeasure
            .AnyAsync(u => u.Abbreviation == unit.Abbreviation, ct);
        if (exists)
        {
            throw new InventoryDomainException(
                $"Unit of measure abbreviation '{unit.Abbreviation}' already exists.",
                InventoryErrorKind.Conflict);
        }

        _dbContext.UnitsOfMeasure.Add(unit);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Unit of measure abbreviation '{unit.Abbreviation}' already exists.",
            ct);

        return ToDto(unit);
    }

    public async Task<UnitOfMeasureDto> UpdateUnitAsync(Guid id, UpdateUnitOfMeasureRequest request, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new InventoryDomainException($"Unit of measure '{id}' was not found.", InventoryErrorKind.NotFound);

        var trimmedAbbr = request.Abbreviation?.Trim() ?? string.Empty;
        var duplicate = await _dbContext.UnitsOfMeasure
            .AnyAsync(u => u.Id != id && u.Abbreviation == trimmedAbbr, ct);
        if (duplicate)
        {
            throw new InventoryDomainException(
                $"Unit of measure abbreviation '{trimmedAbbr}' already exists.",
                InventoryErrorKind.Conflict);
        }

        if (request.Precision < unit.Precision)
        {
            var nonZeroBalances = await (from b in _dbContext.StockBalances.AsNoTracking()
                                         join p in _dbContext.Products.AsNoTracking() on b.ProductId equals p.Id
                                         where p.UnitOfMeasureId == id && b.QuantityOnHand != 0m
                                         select b.QuantityOnHand)
                .ToListAsync(ct);

            foreach (var qty in nonZeroBalances)
            {
                var normalized = qty / 1.0000000000000000000000000000m;
                if (normalized.Scale > request.Precision)
                {
                    throw new InventoryDomainException(
                        $"Cannot reduce unit of measure precision to {request.Precision} because existing stock balance '{normalized}' has higher decimal precision.",
                        InventoryErrorKind.Conflict);
                }
            }
        }

        unit.Update(request.Name, request.Abbreviation ?? string.Empty, request.Precision);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Unit of measure abbreviation '{trimmedAbbr}' already exists.",
            ct);

        return ToDto(unit);
    }

    public async Task DeactivateUnitAsync(Guid id, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new InventoryDomainException($"Unit of measure '{id}' was not found.", InventoryErrorKind.NotFound);

        unit.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Products ----

    public async Task<PagedResult<ProductDto>> GetProductsAsync(
        string? search,
        Guid? categoryId,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Products.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(p => p.Sku.Contains(term) || p.Name.ToUpper().Contains(term));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(p => p.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.Sku)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => ToDto(p))
            .ToListAsync(ct);

        return new PagedResult<ProductDto>(items, page, pageSize, total);
    }

    public async Task<ProductDto?> GetProductByIdAsync(Guid id, CancellationToken ct)
    {
        var product = await _dbContext.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return product is null ? null : ToDto(product);
    }

    public async Task<ProductDto> CreateProductAsync(CreateProductRequest request, CancellationToken ct)
    {
        var normalizedSku = Product.NormalizeSku(request.Sku);
        if (await _dbContext.Products.AnyAsync(p => p.Sku == normalizedSku, ct))
        {
            throw new InventoryDomainException(
                $"Product with SKU '{normalizedSku}' already exists.",
                InventoryErrorKind.Conflict);
        }

        await EnsureActiveCategoryExistsAsync(request.CategoryId, ct);
        await EnsureActiveUnitExistsAsync(request.UnitOfMeasureId, ct);

        var product = new Product(
            request.Sku,
            request.Name,
            request.CategoryId,
            request.UnitOfMeasureId,
            request.Description);

        _dbContext.Products.Add(product);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Product with SKU '{normalizedSku}' already exists.",
            ct);

        return ToDto(product);
    }

    public async Task<ProductDto> UpdateProductAsync(Guid id, UpdateProductRequest request, CancellationToken ct)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new InventoryDomainException($"Product '{id}' was not found.", InventoryErrorKind.NotFound);

        var normalizedSku = Product.NormalizeSku(request.Sku);
        if (await _dbContext.Products.AnyAsync(p => p.Id != id && p.Sku == normalizedSku, ct))
        {
            throw new InventoryDomainException(
                $"Product with SKU '{normalizedSku}' already exists.",
                InventoryErrorKind.Conflict);
        }

        await EnsureActiveCategoryExistsAsync(request.CategoryId, ct);
        await EnsureActiveUnitExistsAsync(request.UnitOfMeasureId, ct);

        product.SetSku(request.Sku);
        product.Update(request.Name, request.CategoryId, request.UnitOfMeasureId, request.Description);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Product with SKU '{normalizedSku}' already exists.",
            ct);

        return ToDto(product);
    }

    public async Task DeactivateProductAsync(Guid id, CancellationToken ct)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new InventoryDomainException($"Product '{id}' was not found.", InventoryErrorKind.NotFound);

        product.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Warehouses ----

    public async Task<PagedResult<WarehouseDto>> GetWarehousesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Warehouses.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(w => w.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(w => w.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => ToDto(w))
            .ToListAsync(ct);

        return new PagedResult<WarehouseDto>(items, page, pageSize, total);
    }

    public async Task<WarehouseDto?> GetWarehouseByIdAsync(Guid id, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        return warehouse is null ? null : ToDto(warehouse);
    }

    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseRequest request, CancellationToken ct)
    {
        var normalizedCode = Warehouse.NormalizeCode(request.Code);
        if (await _dbContext.Warehouses.AnyAsync(w => w.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Warehouse with code '{normalizedCode}' already exists.",
                InventoryErrorKind.Conflict);
        }

        var warehouse = new Warehouse(request.Code, request.Name, request.Description, request.Address);
        _dbContext.Warehouses.Add(warehouse);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Warehouse with code '{normalizedCode}' already exists.",
            ct);

        return ToDto(warehouse);
    }

    public async Task<WarehouseDto> UpdateWarehouseAsync(Guid id, UpdateWarehouseRequest request, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new InventoryDomainException($"Warehouse '{id}' was not found.", InventoryErrorKind.NotFound);

        var normalizedCode = Warehouse.NormalizeCode(request.Code);
        if (await _dbContext.Warehouses.AnyAsync(w => w.Id != id && w.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Warehouse with code '{normalizedCode}' already exists.",
                InventoryErrorKind.Conflict);
        }

        warehouse.SetCode(request.Code);
        warehouse.Update(request.Name, request.Description, request.Address);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Warehouse with code '{normalizedCode}' already exists.",
            ct);

        return ToDto(warehouse);
    }

    public async Task DeactivateWarehouseAsync(Guid id, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new InventoryDomainException($"Warehouse '{id}' was not found.", InventoryErrorKind.NotFound);

        warehouse.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Storage Locations ----

    public async Task<PagedResult<StorageLocationDto>> GetLocationsByWarehouseAsync(
        Guid warehouseId,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.StorageLocations.AsNoTracking().Where(l => l.WarehouseId == warehouseId);
        if (isActive.HasValue)
        {
            query = query.Where(l => l.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(l => l.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => ToDto(l))
            .ToListAsync(ct);

        return new PagedResult<StorageLocationDto>(items, page, pageSize, total);
    }

    public async Task<StorageLocationDto?> GetLocationByIdAsync(Guid id, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        return location is null ? null : ToDto(location);
    }

    public async Task<StorageLocationDto> CreateLocationAsync(
        Guid warehouseId,
        CreateStorageLocationRequest request,
        CancellationToken ct)
    {
        await EnsureActiveWarehouseExistsAsync(warehouseId, ct);

        var normalizedCode = StorageLocation.NormalizeCode(request.Code);
        if (await _dbContext.StorageLocations.AnyAsync(l => l.WarehouseId == warehouseId && l.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Storage location with code '{normalizedCode}' already exists in warehouse '{warehouseId}'.",
                InventoryErrorKind.Conflict);
        }

        if (request.ParentLocationId.HasValue)
        {
            await EnsureActiveLocationInWarehouseAsync(request.ParentLocationId.Value, warehouseId, ct);
        }

        var location = new StorageLocation(warehouseId, request.Code, request.Name, request.ParentLocationId);
        _dbContext.StorageLocations.Add(location);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Storage location with code '{normalizedCode}' already exists in warehouse '{warehouseId}'.",
            ct);

        return ToDto(location);
    }

    public async Task<StorageLocationDto> UpdateLocationAsync(
        Guid id,
        UpdateStorageLocationRequest request,
        CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new InventoryDomainException($"Storage location '{id}' was not found.", InventoryErrorKind.NotFound);

        var normalizedCode = StorageLocation.NormalizeCode(request.Code);
        if (await _dbContext.StorageLocations.AnyAsync(
            l => l.Id != id && l.WarehouseId == location.WarehouseId && l.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Storage location with code '{normalizedCode}' already exists in warehouse '{location.WarehouseId}'.",
                InventoryErrorKind.Conflict);
        }

        if (request.ParentLocationId.HasValue)
        {
            await EnsureActiveLocationInWarehouseAsync(request.ParentLocationId.Value, location.WarehouseId, ct);
            await EnsureNoLocationCycleAsync(id, request.ParentLocationId.Value, ct);
        }

        location.SetCode(request.Code);
        location.Update(request.Name, request.ParentLocationId);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Storage location with code '{normalizedCode}' already exists in warehouse '{location.WarehouseId}'.",
            ct);

        return ToDto(location);
    }

    public async Task DeactivateLocationAsync(Guid id, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new InventoryDomainException($"Storage location '{id}' was not found.", InventoryErrorKind.NotFound);

        location.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Validation & Mapping Helpers ----

    private async Task EnsureActiveCategoryExistsAsync(Guid categoryId, CancellationToken ct)
    {
        var category = await _dbContext.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == categoryId, ct)
            ?? throw new InventoryDomainException($"Category '{categoryId}' was not found.", InventoryErrorKind.NotFound);

        if (!category.IsActive)
        {
            throw new InventoryDomainException($"Category '{category.Name}' is inactive.");
        }
    }

    private async Task EnsureNoCategoryCycleAsync(Guid categoryId, Guid parentId, CancellationToken ct)
    {
        var currentId = (Guid?)parentId;
        var visited = new HashSet<Guid> { categoryId };

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                throw new InventoryDomainException("Category hierarchy cannot contain a cycle.");
            }

            currentId = await _dbContext.Categories.AsNoTracking()
                .Where(c => c.Id == currentId.Value)
                .Select(c => c.ParentCategoryId)
                .FirstOrDefaultAsync(ct);
        }
    }

    private async Task EnsureActiveUnitExistsAsync(Guid unitId, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unitId, ct)
            ?? throw new InventoryDomainException($"Unit of measure '{unitId}' was not found.", InventoryErrorKind.NotFound);

        if (!unit.IsActive)
        {
            throw new InventoryDomainException($"Unit of measure '{unit.Name}' is inactive.");
        }
    }

    private async Task EnsureActiveWarehouseExistsAsync(Guid warehouseId, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
            ?? throw new InventoryDomainException($"Warehouse '{warehouseId}' was not found.", InventoryErrorKind.NotFound);

        if (!warehouse.IsActive)
        {
            throw new InventoryDomainException($"Warehouse '{warehouse.Code}' is inactive.");
        }
    }

    private async Task EnsureActiveLocationInWarehouseAsync(Guid locationId, Guid warehouseId, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId, ct)
            ?? throw new InventoryDomainException($"Storage location '{locationId}' was not found.", InventoryErrorKind.NotFound);

        if (location.WarehouseId != warehouseId)
        {
            throw new InventoryDomainException(
                $"Storage location '{location.Code}' does not belong to warehouse '{warehouseId}'.");
        }

        if (!location.IsActive)
        {
            throw new InventoryDomainException($"Storage location '{location.Code}' is inactive.");
        }
    }

    private async Task EnsureNoLocationCycleAsync(Guid locationId, Guid parentId, CancellationToken ct)
    {
        var currentId = (Guid?)parentId;
        var visited = new HashSet<Guid> { locationId };

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                throw new InventoryDomainException("Storage location hierarchy cannot contain a cycle.");
            }

            currentId = await _dbContext.StorageLocations.AsNoTracking()
                .Where(l => l.Id == currentId.Value)
                .Select(l => l.ParentLocationId)
                .FirstOrDefaultAsync(ct);
        }
    }

    private async Task SaveChangesHandlingUniqueViolationAsync(string conflictMessage, CancellationToken ct)
    {
        try
        {
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new InventoryDomainException(conflictMessage, InventoryErrorKind.Conflict);
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            return pgEx.SqlState == PostgresErrorCodes.UniqueViolation;
        }

        if (ex.InnerException is SqliteException sqliteEx)
        {
            return sqliteEx.SqliteErrorCode == 19 && sqliteEx.SqliteExtendedErrorCode is 2067 or 1555;
        }

        return false;
    }

    private static CategoryDto ToDto(ProductCategory c) =>
        new(c.Id, c.Name, c.Description, c.ParentCategoryId, c.IsActive, c.CreatedAtUtc, c.UpdatedAtUtc);

    private static UnitOfMeasureDto ToDto(UnitOfMeasure u) =>
        new(u.Id, u.Name, u.Abbreviation, u.Precision, u.IsActive, u.CreatedAtUtc, u.UpdatedAtUtc);

    private static ProductDto ToDto(Product p) =>
        new(p.Id, p.Sku, p.Name, p.Description, p.CategoryId, p.UnitOfMeasureId, p.IsActive, p.CreatedAtUtc, p.UpdatedAtUtc);

    private static WarehouseDto ToDto(Warehouse w) =>
        new(w.Id, w.Code, w.Name, w.Description, w.Address, w.IsActive, w.CreatedAtUtc, w.UpdatedAtUtc);

    private static StorageLocationDto ToDto(StorageLocation l) =>
        new(l.Id, l.WarehouseId, l.Code, l.Name, l.ParentLocationId, l.IsActive, l.CreatedAtUtc, l.UpdatedAtUtc);
}
