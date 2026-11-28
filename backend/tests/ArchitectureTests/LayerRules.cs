using System.Reflection;
using NetArchTest.Rules;

namespace ArchitectureTests;

/// <summary>
/// Clean Architecture dependency rule, enforced per service (MICROSERVICES_DESIGN.md §2.1).
/// Add a new service by adding a row to <see cref="Services"/>.
/// </summary>
public sealed class LayerRules
{
    public static TheoryData<string> Services => ["Catalog"];

    private static readonly string[] Frameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Npgsql",
        "Wolverine",
    ];

    [Theory]
    [MemberData(nameof(Services))]
    public void Domain_depends_on_nothing_but_building_blocks_core(string service)
    {
        var result = Types.InAssembly(Load($"{service}.Domain"))
            .ShouldNot()
            .HaveDependencyOnAny([$"{service}.Application", $"{service}.Infrastructure", $"{service}.Api", "ECommerce.Contracts", .. Frameworks])
            .GetResult();

        Assert(result);
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Application_does_not_depend_on_infrastructure_api_or_frameworks(string service)
    {
        var result = Types.InAssembly(Load($"{service}.Application"))
            .ShouldNot()
            .HaveDependencyOnAny([$"{service}.Infrastructure", $"{service}.Api", .. Frameworks])
            .GetResult();

        Assert(result);
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Infrastructure_does_not_depend_on_api(string service)
    {
        var result = Types.InAssembly(Load($"{service}.Infrastructure"))
            .ShouldNot()
            .HaveDependencyOn($"{service}.Api")
            .GetResult();

        Assert(result);
    }

    [Fact]
    public void Building_blocks_core_is_framework_free()
    {
        var result = Types.InAssembly(Load("BuildingBlocks.Core"))
            .ShouldNot()
            .HaveDependencyOnAny([.. Frameworks, "BuildingBlocks.Infrastructure", "BuildingBlocks.Web"])
            .GetResult();

        Assert(result);
    }

    [Fact]
    public void Contracts_contain_no_dependencies_on_services_or_frameworks()
    {
        var result = Types.InAssembly(Load("ECommerce.Contracts"))
            .ShouldNot()
            .HaveDependencyOnAny([.. Frameworks, "BuildingBlocks", .. ServiceNamespaces()])
            .GetResult();

        Assert(result);
    }

    internal static Assembly Load(string name) => Assembly.Load(name);

    internal static string[] ServiceNamespaces() => [.. Services.Select(row => (string)row.Data)];

    internal static void Assert(NetArchTest.Rules.TestResult result) =>
        (result.FailingTypeNames ?? []).ShouldBeEmpty("Architecture rule violated by these types");
}
