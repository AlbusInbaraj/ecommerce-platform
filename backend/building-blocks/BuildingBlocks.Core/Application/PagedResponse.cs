namespace BuildingBlocks.Core.Application;

/// <summary>Standard offset-paged collection response (API_DESIGN.md §4.3).</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
