using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenERPBuilderKit.Modules.Inventory.Domain;

namespace OpenERPBuilderKit.Modules.Inventory.Persistence;

internal sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("product_categories");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(c => c.Description)
            .HasMaxLength(1000);

        builder.Property(c => c.IsActive)
            .IsRequired();

        builder.HasIndex(c => c.ParentCategoryId);

        builder.HasOne<ProductCategory>()
            .WithMany()
            .HasForeignKey(c => c.ParentCategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable("units_of_measure", t =>
            t.HasCheckConstraint(
                "CK_units_of_measure_precision_range",
                "\"Precision\" >= 0 AND \"Precision\" <= 6"));

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(u => u.Abbreviation)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(u => u.Abbreviation)
            .IsUnique();

        builder.Property(u => u.Precision)
            .IsRequired();

        builder.Property(u => u.IsActive)
            .IsRequired();
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Sku)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(p => p.Sku)
            .IsUnique();

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(p => p.Description)
            .HasMaxLength(2000);

        builder.Property(p => p.IsActive)
            .IsRequired();

        builder.HasOne<ProductCategory>()
            .WithMany()
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(p => p.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouses");

        builder.HasKey(w => w.Id);

        builder.Property(w => w.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.HasIndex(w => w.Code)
            .IsUnique();

        builder.Property(w => w.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(w => w.Description)
            .HasMaxLength(1000);

        builder.Property(w => w.Address)
            .HasMaxLength(500);

        builder.Property(w => w.IsActive)
            .IsRequired();
    }
}

internal sealed class StorageLocationConfiguration : IEntityTypeConfiguration<StorageLocation>
{
    public void Configure(EntityTypeBuilder<StorageLocation> builder)
    {
        builder.ToTable("storage_locations");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(l => l.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(l => l.IsActive)
            .IsRequired();

        builder.HasIndex(l => new { l.WarehouseId, l.Code })
            .IsUnique();

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(l => l.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(l => l.ParentLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", t =>
            t.HasCheckConstraint(
                "CK_stock_movements_quantity_positive",
                "\"Quantity\" > 0"));

        builder.HasKey(m => m.Id);

        builder.Property(m => m.MovementType)
            .IsRequired();

        builder.Property(m => m.Quantity)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(m => m.ReferenceNumber)
            .HasMaxLength(100);

        builder.Property(m => m.Reason)
            .HasMaxLength(500);

        builder.Property(m => m.OccurredAtUtc)
            .IsRequired();

        builder.HasIndex(m => new { m.ProductId, m.WarehouseId, m.OccurredAtUtc });
        builder.HasIndex(m => m.TransferGroupId);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(m => m.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(m => m.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(m => m.StorageLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("stock_balances", t =>
            t.HasCheckConstraint(
                "CK_stock_balances_quantity_non_negative",
                "\"QuantityOnHand\" >= 0"));

        builder.HasKey(b => b.Id);

        builder.Property(b => b.QuantityOnHand)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(b => b.Version)
            .IsRequired()
            .IsConcurrencyToken();

        // Enforce uniqueness for both non-null and null StorageLocationId across SQLite and PostgreSQL.
        builder.HasIndex(b => new { b.ProductId, b.WarehouseId, b.StorageLocationId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NOT NULL");

        builder.HasIndex(b => new { b.ProductId, b.WarehouseId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NULL");

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(b => b.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(b => b.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(b => b.StorageLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockOperationIdempotencyConfiguration : IEntityTypeConfiguration<StockOperationIdempotency>
{
    public void Configure(EntityTypeBuilder<StockOperationIdempotency> builder)
    {
        builder.ToTable("stock_operation_idempotencies");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.IdempotencyKey)
            .IsRequired()
            .HasMaxLength(128);

        builder.HasIndex(i => i.IdempotencyKey)
            .IsUnique();

        builder.Property(i => i.OperationType)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(i => i.RequestHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(i => i.ResponseStatusCode)
            .IsRequired();

        builder.Property(i => i.ResponsePayloadJson)
            .IsRequired();
    }
}
