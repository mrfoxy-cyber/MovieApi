using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using MovieAPI.Contracts.Pagination;

namespace MovieAPI.Data.Extensions;

public static class QueryableExtensions
{
    /// <summary>Keep rows whose projected facts match at least one rule. An empty set matches no rows.</summary>
    public static IQueryable<T> WhereAny<T, TFacts>(
        this IQueryable<T> query,
        Expression<Func<T, TFacts>> facts,
        IEnumerable<Expression<Func<TFacts, bool>>> rules)
    {
        // EF inlines each invocation into one SQL WHERE clause.
        Expression? condition = null;
        foreach (var rule in rules)
        {
            var match = Expression.Invoke(rule, facts.Body);
            condition = condition is null ? match : Expression.OrElse(condition, match);
        }

        if (condition is null) return query.Where(_ => false);
        return query.Where(Expression.Lambda<Func<T, bool>>(condition, facts.Parameters));
    }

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
