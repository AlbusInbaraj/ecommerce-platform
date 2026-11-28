using BuildingBlocks.Testing;
using Catalog.Domain.Common;

namespace Catalog.Tests.Unit.Domain;

[Trait(TestCategories.Name, TestCategories.Unit)]
public sealed class SlugTests
{
    [Theory]
    [InlineData("running")]
    [InlineData("running-shoes")]
    [InlineData("t-shirts-2026")]
    public void Create_accepts_valid_slugs(string value) =>
        Slug.Create(value).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("Running")]
    [InlineData("running shoes")]
    [InlineData("-running")]
    [InlineData("running--shoes")]
    public void Create_rejects_invalid_slugs(string value)
    {
        var result = Slug.Create(value);

        result.IsSuccess.ShouldBeFalse();
        result.Error!.Code.ShouldBe("catalog.invalid_slug");
    }

    [Theory]
    [InlineData("Men's Running Shoes", "men-s-running-shoes")]
    [InlineData("  T-Shirts  ", "t-shirts")]
    [InlineData("Bags & Watches", "bags-watches")]
    public void FromName_builds_a_slug_from_a_display_name(string name, string expected) =>
        Slug.FromName(name).Value.Value.ShouldBe(expected);
}
