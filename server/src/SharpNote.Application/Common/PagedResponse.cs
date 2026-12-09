namespace SharpNote.Application.Common;

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;

    public static PagedResponse<T> From<TSource>(
        IReadOnlyList<TSource> items,
        int page,
        int pageSize,
        int totalCount,
        Func<TSource, T> map
    ) => new(items.Select(map).ToList(), page, pageSize, totalCount);
}
