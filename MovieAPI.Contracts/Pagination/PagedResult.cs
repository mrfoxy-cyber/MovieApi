namespace MovieAPI.Contracts.Pagination;

public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalItems,
    int CurrentPage,
    int PageSize)
{
    public int TotalPages => (int)Math.Ceiling((double)TotalItems / PageSize);

    public static PagedResult<T> Create(IReadOnlyList<T> items, int totalItems, int currentPage, int pageSize)
    {
        return new PagedResult<T>(items, totalItems, currentPage, pageSize);
    }
}