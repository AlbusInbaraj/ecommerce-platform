using BuildingBlocks.Testing;
using Catalog.Domain.Common;
using Catalog.Domain.Products;

namespace Catalog.Tests.Unit.Domain;

[Trait(TestCategories.Name, TestCategories.Unit)]
public sealed class CategoryTests
{
    private static Slug S(string value) => Slug.Create(value).Value;

    [Fact]
    public void CreateRoot_creates_an_active_top_level_category()
    {
        var category = Category.CreateRoot("  Footwear ", S("footwear")).Value;

        category.Name.ShouldBe("Footwear");
        category.Depth.ShouldBe(1);
        category.ParentId.ShouldBeNull();
        category.IsActive.ShouldBeTrue();
        category.Id.Version.ShouldBe(7); // UUIDv7: time-ordered, index friendly
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateRoot_rejects_an_empty_name(string name) =>
        Category.CreateRoot(name, S("x")).Error!.Code.ShouldBe("catalog.invalid_category_name");

    [Fact]
    public void CreateRoot_rejects_a_name_that_is_too_long() =>
        Category.CreateRoot(new string('a', Category.NameMaxLength + 1), S("x")).IsSuccess.ShouldBeFalse();

    [Fact]
    public void CreateChild_links_to_the_parent_one_level_deeper()
    {
        var root = Category.CreateRoot("Footwear", S("footwear")).Value;

        var child = Category.CreateChild(root, "Running", S("footwear-running")).Value;

        child.ParentId.ShouldBe(root.Id);
        child.Depth.ShouldBe(2);
    }

    [Fact]
    public void CreateChild_rejects_nesting_deeper_than_the_maximum()
    {
        var level1 = Category.CreateRoot("A", S("a")).Value;
        var level2 = Category.CreateChild(level1, "B", S("b")).Value;
        var level3 = Category.CreateChild(level2, "C", S("c")).Value;

        var result = Category.CreateChild(level3, "D", S("d"));

        result.Error!.Code.ShouldBe("catalog.category_too_deep");
    }

    [Fact]
    public void CreateChild_rejects_an_inactive_parent()
    {
        var root = Category.CreateRoot("Footwear", S("footwear")).Value;
        root.Deactivate();

        Category.CreateChild(root, "Running", S("running")).Error!.Code.ShouldBe("catalog.category_inactive");
    }
}
