using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenERPBuilderKit.Infrastructure.Modules;
using OpenERPBuilderKit.Infrastructure.Persistence;
using OpenERPBuilderKit.Modules.Identity.Persistence;

namespace OpenERPBuilderKit.Modules.Identity;

/// <summary>
/// Identity module registration and endpoint configuration.
/// </summary>
public sealed class IdentityModule : IWebModule
{
    public string Name => "identity";

    public string DisplayName => "Identity & Access";

    public Version Version => new(0, 1, 0);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext, SqliteIdentityDbContext, PostgresIdentityDbContext>(
            configuration,
            IdentityDbContext.SchemaName);

        // Identity services (authentication, RBAC, password hashing) will be registered in Milestone 3.
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/identity")
            .WithTags("Identity");

        group.MapGet("/status", () => Results.Ok(new
        {
            module = Name,
            displayName = DisplayName,
            version = Version.ToString(),
            status = "FoundationReady"
        }))
        .WithName("GetIdentityModuleStatus")
        .WithSummary("Returns the Identity module foundation status.");
    }
}
