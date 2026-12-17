using Microsoft.EntityFrameworkCore;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Data.Extensions;

public static class PaginationExtensions
{
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IOrderedQueryable<T> query,
        PagingParameters paging)
    {
        var totalItems = await query.CountAsync();
        var offset = ((long)paging.Page - 1) * paging.PageSize;

        if (offset >= totalItems)
        {
            return new PagedResult<T>(
                Array.Empty<T>(), totalItems, paging.Page, paging.PageSize);
        }

        var items = await query
            .Skip((int)offset)
            .Take(paging.PageSize)
            .ToListAsync();

        return new PagedResult<T>(
            items, totalItems, paging.Page, paging.PageSize);
    }
}
