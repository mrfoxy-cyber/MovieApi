using System.Linq.Expressions;
using System.Reflection;
using System.Xml.Linq;
using MovieAPI.Core.Changes;
using MovieAPI.Services.BusinessRules;

// Report failures as build errors so the missing input is visible in the IDE.
try
{
    ReadInputs().Save(args.Single());
    return 0;
}
catch (InvalidOperationException error)
{
    Console.Error.WriteLine($"RuleInputs : error RI001: {error.Message}");
    return 1;
}

static XElement ReadInputs()
{
    var plan = BusinessRuleValidator.Plan;
    var declared = typeof(BusinessRuleValidator).Assembly.GetTypes()
        .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        .Where(f => typeof(RuleInput).IsAssignableFrom(f.FieldType)).ToHashSet();
    var result = new XElement("inputs");
    foreach (var assignment in Assignments(plan.Body))
    {
        // SQL predicates consume saved facts and are independent of the frontier.
        if (assignment.Expression is MemberExpression { Expression: null } predicate &&
            typeof(LambdaExpression).IsAssignableFrom(predicate.Type)) continue;
        if (assignment.Expression is not MethodCallExpression
            {
                Object: MemberExpression { Member: FieldInfo { IsInitOnly: true } field },
                Method.Name: nameof(RuleInput<bool>.Evaluate),
                Arguments: [var argument]
            } || argument != plan.Parameters[0] || !declared.Remove(field) || field.GetValue(null) is not RuleInput input)
            throw new InvalidOperationException($"Bind {assignment.Member.Name} to a distinct static readonly RuleInput evaluated on the frontier.");

        var name = $"{field.DeclaringType!.Name}.{field.Name}";
        if (input.RuleIds.IsDefaultOrEmpty || input.RuleIds.Distinct().Count() != input.RuleIds.Length)
            throw new InvalidOperationException($"{name} needs one or more distinct rule IDs.");

        var visitor = new FrontierReads(name);
        visitor.Visit(input.Expression.Body);
        if (visitor.Paths.Count == 0)
            throw new InvalidOperationException($"{name} does not read any frontier properties.");

        foreach (var id in input.RuleIds)
            foreach (var path in visitor.Paths)
                result.Add(new XElement("input", new XAttribute("rule", id), new XAttribute("path", path),
                    new XAttribute("name", name), new XAttribute("target", assignment.Member.Name),
                    input.RuleIds.Where(other => other != id).Select(other => new XElement("shared", other))));
    }

    if (declared.Count > 0)
        throw new InvalidOperationException("Unplanned rule inputs: " +
            string.Join(", ", declared.Select(f => $"{f.DeclaringType!.Name}.{f.Name}")));
    return result;
}

static IEnumerable<MemberAssignment> Assignments(Expression expression)
{
    if (expression is not MemberInitExpression initializer)
        throw new InvalidOperationException("The validation plan must be a member initializer.");

    foreach (var binding in initializer.Bindings)
    {
        if (binding is not MemberAssignment assignment)
            throw new InvalidOperationException($"Expected an assignment for {binding.Member.Name}.");
        if (assignment.Expression is MemberInitExpression nested)
        {
            foreach (var child in Assignments(nested)) yield return child;
        }
        else yield return assignment;
    }
}

sealed class FrontierReads(string input) : ExpressionVisitor
{
    public SortedSet<string> Paths { get; } = new(StringComparer.Ordinal);

    protected override Expression VisitMember(MemberExpression node)
    {
        // Stop at the changed value. Nullable.HasValue and collection operations are not additional edits.
        if (node.Expression is MemberExpression { Expression: ParameterExpression parent } settings &&
            parent.Type == typeof(ChangeFrontier) && settings.Type == typeof(SettingEdits))
            Paths.Add($"{settings.Member.Name}.{node.Member.Name}");
        else if (node.Expression?.Type == typeof(ChangeFrontier) &&
                 node.Type != typeof(SettingEdits) && node.Type != typeof(EntityIds))
            Paths.Add(node.Member.Name);
        else
            return base.VisitMember(node);
        return node;
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Object is MemberExpression ids && ids.Type == typeof(EntityIds) &&
            ids.Expression?.Type == typeof(ChangeFrontier) && node.Method.Name == nameof(EntityIds.For))
        {
            Paths.Add($"{ids.Member.Name}.For<{node.Method.GetGenericArguments().Single().Name}>()");
            return node;
        }
        return base.VisitMethodCall(node);
    }

    protected override Expression VisitParameter(ParameterExpression node) =>
        node.Type == typeof(ChangeFrontier)
            ? throw new InvalidOperationException($"{input} must select specific frontier fields, settings or typed keys.")
            : node;
}
