using MovieAPI.ApiContracts.Pagination;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Presentation.Mappers;

public static class PagedResponseMapper
{
    public static PagedResponse<TDestination> ToPagedResponse<TSource, TDestination>(
        this PagedResult<TSource> page,
        Func<TSource, TDestination> map)
    {
        return new PagedResponse<TDestination>(
            Items: page.Items.Select(map).ToArray(),
            TotalItems: page.TotalItems,
            CurrentPage: page.CurrentPage,
            PageSize: page.PageSize,
            TotalPages: page.TotalPages
        );
    }
}
