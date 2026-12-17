using System.Linq.Expressions;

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
}
