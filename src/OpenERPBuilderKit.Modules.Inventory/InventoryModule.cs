using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenERPBuilderKit.Core.Security;
using OpenERPBuilderKit.Infrastructure.Modules;
using OpenERPBuilderKit.Infrastructure.Persistence;
using OpenERPBuilderKit.Modules.Inventory.Application;
using OpenERPBuilderKit.Modules.Inventory.Endpoints;
using OpenERPBuilderKit.Modules.Inventory.Persistence;

namespace OpenERPBuilderKit.Modules.Inventory;

/// <summary>
/// Inventory module registration, permission declaration, and endpoint configuration.
/// </summary>
public sealed class InventoryModule : IWebModule, IPermissionProvider
{
    public string Name => InventoryPermissions.ModuleName;

    public string DisplayName => "Inventory Management";

    public Version Version => new(0, 2, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => InventoryPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext, SqliteInventoryDbContext, PostgresInventoryDbContext>(
            configuration,
            InventoryDbContext.SchemaName);

        services.AddScoped<InventoryCatalogService>();
        services.AddScoped<InventoryStockService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapInventoryEndpoints();
    }
}
