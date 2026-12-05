using OpenERPBuilderKit.Core.Security;

namespace OpenERPBuilderKit.Modules.Inventory;

public static class InventoryPermissions
{
    public const string ModuleName = "inventory";

    public const string ProductsRead = "inventory.products.read";
    public const string ProductsManage = "inventory.products.manage";

    public const string CategoriesRead = "inventory.categories.read";
    public const string CategoriesManage = "inventory.categories.manage";

    public const string UnitsRead = "inventory.units.read";
    public const string UnitsManage = "inventory.units.manage";

    public const string WarehousesRead = "inventory.warehouses.read";
    public const string WarehousesManage = "inventory.warehouses.manage";

    public const string StockRead = "inventory.stock.read";
    public const string StockOpen = "inventory.stock.open";
    public const string StockReceive = "inventory.stock.receive";
    public const string StockIssue = "inventory.stock.issue";
    public const string StockAdjust = "inventory.stock.adjust";
    public const string StockTransfer = "inventory.stock.transfer";
    public const string StockReverse = "inventory.stock.reverse";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(ProductsRead, ModuleName, "Read Products", "View products and catalog details."),
        new(ProductsManage, ModuleName, "Manage Products", "Create, update, and deactivate products."),
        new(CategoriesRead, ModuleName, "Read Categories", "View product categories."),
        new(CategoriesManage, ModuleName, "Manage Categories", "Create, update, and deactivate product categories."),
        new(UnitsRead, ModuleName, "Read Units of Measure", "View units of measure and precision."),
        new(UnitsManage, ModuleName, "Manage Units of Measure", "Create, update, and deactivate units of measure."),
        new(WarehousesRead, ModuleName, "Read Warehouses", "View warehouses and storage locations."),
        new(WarehousesManage, ModuleName, "Manage Warehouses", "Create, update, and deactivate warehouses and storage locations."),
        new(StockRead, ModuleName, "Read Stock & Movements", "View stock balances, movement ledger, and reconciliation."),
        new(StockOpen, ModuleName, "Record Opening Stock", "Record initial opening stock balances."),
        new(StockReceive, ModuleName, "Receive Stock", "Record incoming stock receipts."),
        new(StockIssue, ModuleName, "Issue Stock", "Record outgoing stock issues."),
        new(StockAdjust, ModuleName, "Adjust Stock", "Record positive or negative stock adjustments."),
        new(StockTransfer, ModuleName, "Transfer Stock", "Transfer stock between warehouses and storage locations."),
        new(StockReverse, ModuleName, "Reverse Stock Transfers", "Create compensating reversals for stock transfers.")
    ];
}
