using System.Collections.Immutable;
using System.Linq.Expressions;
using MovieAPI.Core.Changes;

namespace MovieAPI.Services.BusinessRules;

/// <summary>One calculation in the validation plan. The guide reads the same expression that runs on each save.</summary>
internal abstract class RuleInput(ImmutableArray<string> ruleIds, LambdaExpression expression)
{
    public ImmutableArray<string> RuleIds { get; } = ruleIds;
    public LambdaExpression Expression { get; } = expression;
}

internal sealed class RuleInput<T>(ImmutableArray<string> ruleIds, Expression<Func<ChangeFrontier, T>> expression)
    : RuleInput(ruleIds, expression)
{
    private readonly Func<ChangeFrontier, T> evaluate = expression.Compile();

    public T Evaluate(ChangeFrontier changes) => evaluate(changes);
}
