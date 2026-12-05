using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace OpenERPBuilderKit.Tests.Integration;

/// <summary>
/// WebApplicationFactory using an isolated temporary SQLite database per fixture.
/// </summary>
public class ApiWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    protected string DatabasePath { get; } = Path.Combine(
        Path.GetTempPath(),
        $"openerpbuilderkit_test_{Guid.NewGuid():N}.db");

    protected virtual IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Database:Provider"] = "Sqlite",
        ["Database:ConnectionString"] = $"Data Source={DatabasePath};Pooling=False",
        ["Database:AutoMigrateOnStartup"] = "true"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();

        try
        {
            if (File.Exists(DatabasePath))
            {
                File.Delete(DatabasePath);
            }
        }
        catch (IOException)
        {
            // Ignore transient SQLite file locks on Windows during teardown.
        }
    }
}

/// <summary>
/// Host whose database has never been migrated (auto-migration disabled).
/// </summary>
public sealed class UnmigratedApiWebApplicationFactory : ApiWebApplicationFactory
{
    public UnmigratedApiWebApplicationFactory()
    {
        // An existing but empty database: reachable, with every module migration pending.
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
    }

    protected override IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Database:Provider"] = "Sqlite",
        ["Database:ConnectionString"] = $"Data Source={DatabasePath};Pooling=False",
        ["Database:AutoMigrateOnStartup"] = "false"
    };
}

/// <summary>
/// Host whose database cannot be opened (read-only mode on a file in a directory that does not exist).
/// </summary>
public sealed class UnreachableDatabaseApiWebApplicationFactory : ApiWebApplicationFactory
{
    protected override IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Database:Provider"] = "Sqlite",
        ["Database:ConnectionString"] =
            $"Data Source={Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}", "none.db")};Mode=ReadOnly;Pooling=False",
        ["Database:AutoMigrateOnStartup"] = "false"
    };
}
