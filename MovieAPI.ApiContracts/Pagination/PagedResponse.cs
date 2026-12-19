namespace MovieAPI.ApiContracts.Pagination;

public interface IPagedResponse
{
    int CurrentPage { get; }
    int Count { get; }
    int TotalItems { get; }
}

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int TotalItems,
    int CurrentPage,
    int PageSize,
    int TotalPages
) : IPagedResponse
{
    int IPagedResponse.Count => Items.Count;
}
