namespace BuildingBlocks.Testing;

/// <summary>Trait values used to split fast and slow tests: <c>dotnet test --filter Category=Unit</c>.</summary>
public static class TestCategories
{
    public const string Name = "Category";
    public const string Unit = "Unit";
    public const string Integration = "Integration";
}
