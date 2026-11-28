using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Testing;
using BuildingBlocks.Testing.Containers;
using Catalog.Application.Products.GetCategoryTree;

namespace Catalog.Tests.Integration;

[Trait(TestCategories.Name, TestCategories.Integration)]
public sealed class CategoryEndpointsTests(PostgresContainerFixture postgres) : IAsyncLifetime
{
    private CatalogApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = new CatalogApiFactory(postgres);
        await _factory.InitializeAsync();
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Get_categories_returns_the_seeded_tree_anonymously()
    {
        var response = await _client.GetAsync(new Uri("/api/v1/categories", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.Public.ShouldBeTrue();

        var tree = await response.Content.ReadFromJsonAsync<List<CategoryNodeResponse>>(TestContext.Current.CancellationToken);
        tree.ShouldNotBeNull();
        tree.Select(c => c.Slug).ShouldBe(["footwear", "clothing", "accessories"]);
        tree[0].Children.Select(c => c.Name).ShouldBe(["Running", "Hiking", "Casual"]);
    }

    [Fact]
    public async Task Unknown_api_version_is_rejected()
    {
        var response = await _client.GetAsync(new Uri("/api/v9/categories", UriKind.Relative), TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeFalse();
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_report_healthy(string path)
    {
        var response = await _client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
