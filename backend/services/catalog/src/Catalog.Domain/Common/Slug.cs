using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Core.Results;

namespace Catalog.Domain.Common;

/// <summary>URL-safe identifier such as "running-shoes": lowercase letters, digits and single hyphens.</summary>
public readonly partial record struct Slug
{
    public const int MaxLength = 120;

    private Slug(string value) => Value = value;

    public string Value { get; }

    public static Result<Slug> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || !SlugPattern().IsMatch(value))
        {
            return CatalogErrors.InvalidSlug(value);
        }

        return new Slug(value);
    }

    /// <summary>Builds a slug from a display name, e.g. "Men's Running Shoes" → "men-s-running-shoes".</summary>
    public static Result<Slug> FromName(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var ch in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return Create(builder.ToString().Trim('-'));
    }

    /// <summary>For the persistence layer only: values in the database were validated when written.</summary>
    public static Slug Rehydrate(string value) => new(value);

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}
