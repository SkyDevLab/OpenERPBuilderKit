using System.Reflection;
using Microsoft.EntityFrameworkCore;
using OpenERPBuilderKit.Core.Modules;
using OpenERPBuilderKit.Core.Persistence;
using OpenERPBuilderKit.Infrastructure.Persistence;

namespace OpenERPBuilderKit.Tests.Architecture;

/// <summary>
/// Enforces the modular-monolith dependency rules on compiled assemblies (see docs/architecture/README.md).
/// Module assemblies are discovered from the test output folder (which receives every module the API references);
/// <see cref="ModuleCoverageTests"/> independently proves that this set equals the modules the API composes.
/// </summary>
public sealed class DependencyRulesTests
{
    private const string Prefix = "OpenERPBuilderKit";
    private const string ModulePrefix = "OpenERPBuilderKit.Modules.";
    private const string ContractsSuffix = ".Contracts";

    private static readonly Assembly CoreAssembly = typeof(IModule).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(ModuleDbContext).Assembly;

    public static TheoryData<string> ModuleAssemblyNames()
    {
        var data = new TheoryData<string>();
        foreach (var assembly in ModuleAssemblies())
        {
            data.Add(assembly.GetName().Name!);
        }

        return data;
    }

    [Fact]
    public void Core_DoesNotReferenceInfrastructureModulesApiOrFrameworks()
    {
        var references = ReferenceNames(CoreAssembly);

        Assert.DoesNotContain(references, r => r.StartsWith(Prefix, StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith("Npgsql", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_DoesNotDependOnModulesOrApi()
    {
        var references = ReferenceNames(InfrastructureAssembly)
            .Where(r => r.StartsWith(Prefix, StringComparison.Ordinal))
            .ToList();

        Assert.Equal([CoreAssembly.GetName().Name!], references);
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void Module_ReferencesOtherModulesOnlyThroughContracts(string moduleName)
    {
        var assembly = Assembly.Load(moduleName);
        var ownRoot = RootModuleName(moduleName);

        var violations = ReferenceNames(assembly)
            .Where(r => r.StartsWith(ModulePrefix, StringComparison.Ordinal))
            .Where(r => RootModuleName(r) != ownRoot)
            .Where(r => !r.EndsWith(ContractsSuffix, StringComparison.Ordinal))
            .ToList();

        Assert.True(violations.Count == 0,
            $"{moduleName} references module implementation assemblies: {string.Join(", ", violations)}. " +
            "Depend on the other module's .Contracts assembly instead.");
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void Module_DoesNotReferenceApiHost(string moduleName)
    {
        Assert.DoesNotContain("OpenERPBuilderKit.Api", ReferenceNames(Assembly.Load(moduleName)));
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void ContractsAssemblies_ArePure(string moduleName)
    {
        if (!moduleName.EndsWith(ContractsSuffix, StringComparison.Ordinal))
        {
            return;
        }

        var references = ReferenceNames(Assembly.Load(moduleName));

        Assert.DoesNotContain(references, r => r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => r == InfrastructureAssembly.GetName().Name);
        Assert.DoesNotContain(references, r =>
            r.StartsWith(ModulePrefix, StringComparison.Ordinal) && !r.EndsWith(ContractsSuffix, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void Module_PersistenceTypesAreNotPublic(string moduleName)
    {
        var assembly = Assembly.Load(moduleName);

        var exposed = assembly.GetExportedTypes()
            .Where(t => typeof(DbContext).IsAssignableFrom(t)
                || t.GetInterfaces().Any(i => i.IsGenericType
                    && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(exposed.Count == 0,
            $"{moduleName} exposes persistence types publicly: {string.Join(", ", exposed)}. " +
            "Other modules must not access its DbContext, entities' mappings or tables.");
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void Module_DbContextsDeriveFromModuleDbContext(string moduleName)
    {
        var contexts = Assembly.Load(moduleName).GetTypes()
            .Where(t => typeof(DbContext).IsAssignableFrom(t))
            .ToList();

        Assert.All(contexts, t => Assert.True(
            typeof(ModuleDbContext).IsAssignableFrom(t),
            $"{t.FullName} must derive from {nameof(ModuleDbContext)}."));
    }

    [Theory]
    [MemberData(nameof(ModuleAssemblyNames))]
    public void Module_ContextsMapOnlyOwnEntitiesIntoOwnSchema(string moduleName)
    {
        var assembly = Assembly.Load(moduleName);
        var contextTypes = assembly.GetTypes()
            .Where(t => typeof(ModuleDbContext).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        foreach (var contextType in contextTypes)
        {
            using var context = CreateContext(contextType);
            var schema = context.Schema;

            foreach (var entity in context.Model.GetEntityTypes().Where(e => !e.IsOwned()))
            {
                Assert.True(
                    entity.ClrType.Assembly == assembly || entity.ClrType.Assembly == CoreAssembly,
                    $"{contextType.Name} maps foreign entity {entity.ClrType.FullName}.");

                if (context.Provider == DatabaseProvider.PostgreSQL)
                {
                    Assert.Equal(schema, entity.GetSchema());
                }
                else
                {
                    Assert.StartsWith($"{schema}_", entity.GetTableName(), StringComparison.Ordinal);
                }
            }
        }
    }

    private static ModuleDbContext CreateContext(Type contextType)
    {
        var provider = contextType.Name.StartsWith("Postgres", StringComparison.Ordinal)
            ? DatabaseProvider.PostgreSQL
            : DatabaseProvider.Sqlite;
        var connectionString = provider == DatabaseProvider.PostgreSQL ? "Host=localhost;Database=unused" : "Data Source=:memory:";

        var builderType = typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType);
        var builder = (DbContextOptionsBuilder)Activator.CreateInstance(builderType)!;
        var schema = (string)contextType.GetProperty(nameof(ModuleDbContext.Schema))!.GetValue(
            System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(contextType))!;
        ModuleDbContextOptions.Configure(builder, provider, connectionString, schema);

        return (ModuleDbContext)Activator.CreateInstance(contextType, builder.Options)!;
    }

    internal static IEnumerable<Assembly> ModuleAssemblies() =>
        Directory.GetFiles(AppContext.BaseDirectory, $"{ModulePrefix}*.dll")
            .Select(path => Assembly.Load(Path.GetFileNameWithoutExtension(path)))
            .OrderBy(a => a.GetName().Name, StringComparer.Ordinal);

    private static List<string> ReferenceNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

    private static string RootModuleName(string assemblyName) =>
        assemblyName.EndsWith(ContractsSuffix, StringComparison.Ordinal)
            ? assemblyName[..^ContractsSuffix.Length]
            : assemblyName;
}
