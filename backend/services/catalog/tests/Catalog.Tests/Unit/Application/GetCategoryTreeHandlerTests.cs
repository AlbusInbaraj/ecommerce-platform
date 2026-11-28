using BuildingBlocks.Testing;
using Catalog.Application.Abstractions;
using Catalog.Application.Products.GetCategoryTree;
using NSubstitute;

namespace Catalog.Tests.Unit.Application;

[Trait(TestCategories.Name, TestCategories.Unit)]
public sealed class GetCategoryTreeHandlerTests
{
    private readonly ICategoryReadStore _store = Substitute.For<ICategoryReadStore>();

    [Fact]
    public async Task Builds_a_tree_ordered_by_sort_order()
    {
        var footwear = Guid.CreateVersion7();
        var clothing = Guid.CreateVersion7();
        _store.GetActiveCategoriesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CategoryRow(clothing, null, "Clothing", "clothing", 1),
            new CategoryRow(Guid.CreateVersion7(), footwear, "Hiking", "footwear-hiking", 1),
            new CategoryRow(footwear, null, "Footwear", "footwear", 0),
            new CategoryRow(Guid.CreateVersion7(), footwear, "Running", "footwear-running", 0),
        ]);

        var result = await new GetCategoryTreeHandler(_store).HandleAsync(new GetCategoryTreeQuery(), CancellationToken.None);

        var tree = result.Value;
        tree.Select(n => n.Name).ShouldBe(["Footwear", "Clothing"]);
        tree[0].Children.Select(n => n.Name).ShouldBe(["Running", "Hiking"]);
        tree[1].Children.ShouldBeEmpty();
    }

    [Fact]
    public async Task Hides_children_whose_parent_is_not_active()
    {
        // The store returns only active rows, so a child of an inactive parent has no reachable parent.
        _store.GetActiveCategoriesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CategoryRow(Guid.CreateVersion7(), Guid.CreateVersion7(), "Orphan", "orphan", 0),
        ]);

        var result = await new GetCategoryTreeHandler(_store).HandleAsync(new GetCategoryTreeQuery(), CancellationToken.None);

        result.Value.ShouldBeEmpty();
    }
}
