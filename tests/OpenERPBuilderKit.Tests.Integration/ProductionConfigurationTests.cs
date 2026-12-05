using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace OpenERPBuilderKit.Tests.Integration;

public sealed class ProductionConfigurationTests
{
    [Fact]
    public void ProductionHost_FailsFast_WhenConnectionStringIsMissing()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Database:ConnectionString"] = "" }));
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var root = ex;
        while (root is not InvalidOperationException && root.InnerException is not null)
        {
            root = root.InnerException;
        }

        Assert.IsType<InvalidOperationException>(root);
        Assert.Contains("Database:ConnectionString", root.Message);
    }

    [Fact]
    public void AppSettingsFiles_ContainNoDatabaseCredentials()
    {
        var apiDirectory = FindApiProjectDirectory();
        var files = Directory.GetFiles(apiDirectory, "appsettings*.json");
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Password", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Pwd=", text, StringComparison.OrdinalIgnoreCase);
        }

        using var production = JsonDocument.Parse(File.ReadAllText(Path.Combine(apiDirectory, "appsettings.Production.json")));
        var database = production.RootElement.GetProperty("Database");
        Assert.Equal("PostgreSQL", database.GetProperty("Provider").GetString());
        Assert.False(database.TryGetProperty("ConnectionString", out _));
    }

    private static string FindApiProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "OpenERPBuilderKit.Api");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/OpenERPBuilderKit.Api from the test output directory.");
    }
}
