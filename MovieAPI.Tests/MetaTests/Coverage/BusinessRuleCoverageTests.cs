using System.Linq.Expressions;
using System.Reflection;
using System.Xml.Linq;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;
using MovieAPI.Tests.Fixtures;
using Xunit;

namespace MovieAPI.Tests.MetaTests.Coverage;

[Trait("Priority", "Critical")]
public class BusinessRuleCoverageTests
{
    [Fact]
    public void EveryTestHasOneRecognizedPriority()
    {
        foreach (var test in TestMethods())
        {
            Assert.True(Priorities(test) is ["Critical" or "High" or "Normal"],
                $"{test.DeclaringType!.Name}.{test.Name} needs exactly one Priority (Critical, High or Normal).");
            Assert.True(!Traits(test.DeclaringType!, "BusinessRule").Any(),
                $"Place BusinessRule traits on individual tests in {test.DeclaringType!.Name}.");
            Assert.Empty(Traits(test.DeclaringType!, "TestCase"));
        }
    }

    [Fact]
    public void GuideListsEachCatalogueMappingAndLinksRulesSharingAPlanField()
    {
        var inputs = GuideInputs();
        var mappings = SourceRules().SelectMany(rule => rule.Elements("input").Select(input =>
            (rule.Attribute("id")!.Value, input.Attribute("path")!.Value, input.Attribute("target")!.Value)));
        Assert.Equal(mappings.Order(), inputs.Select(row => (row.Rule, row.Path, row.Target)).Order());
        foreach (var group in inputs.GroupBy(row => row.Target))
        {
            var consumers = group.Select(row => row.Rule).Distinct().Order().ToArray();
            foreach (var row in group)
            {
                Assert.Equal(consumers.Where(rule => rule != row.Rule), row.Shared.Order());
                Assert.Equal(consumers, group.Where(other => other.Path == row.Path).Select(other => other.Rule).Order());
            }
        }

        Assert.Equal(["BR-001", "BR-009", "BR-010"],
            inputs.Where(row => row.Target == nameof(RelationshipPlan.DeletedMovies)).Select(row => row.Rule).Order());
    }

    [Fact]
    public void CatalogueUsesKnownFrontierPathsAndCoversAllPlanFields()
    {
        var inputs = GuideInputs();
        var paths = typeof(ChangeFrontier).GetProperties()
            .Where(p => p.PropertyType != typeof(SettingEdits) && p.PropertyType != typeof(EntityIds))
            .Select(p => p.Name).ToHashSet();
        foreach (var setting in typeof(SettingEdits).GetProperties())
            paths.Add($"{nameof(ChangeFrontier.Settings)}.{setting.Name}");
        foreach (var model in typeof(MovieMetadata).Assembly.GetTypes().Where(t => t.Namespace == typeof(MovieMetadata).Namespace))
        {
            paths.Add($"{nameof(ChangeFrontier.Added)}.For<{model.Name}>()");
            paths.Add($"{nameof(ChangeFrontier.Deleted)}.For<{model.Name}>()");
        }
        foreach (var input in inputs)
            Assert.Contains(input.Path, paths);

        var fields = new[] { typeof(ValidationPlan), typeof(RelationshipPlan), typeof(MovieLimitPlan) }
            .SelectMany(type => type.GetProperties())
            .Where(p => p.SetMethod != null && p.PropertyType != typeof(RelationshipPlan) &&
                p.PropertyType != typeof(MovieLimitPlan) && p.PropertyType != typeof(ChangeFrontier) &&
                !typeof(LambdaExpression).IsAssignableFrom(p.PropertyType));
        Assert.Equal(fields.Select(p => p.Name).Order(), inputs.Select(row => row.Target).Distinct().Order());
    }

    [Fact]
    public void FrontierIndexLinksEachEditToEveryConsumingRuleOnce()
    {
        var index = TableRows("frontier-index").ToDictionary(row => row.Element("th")!.Value,
            row => row.Descendants("a").Select(a => a.Attribute("href")!.Value).ToArray());
        var inputs = GuideInputs().GroupBy(row => row.Path).ToArray();
        Assert.Equal(inputs.Length, index.Count);
        foreach (var group in inputs)
            Assert.Equal(group.Select(row => $"#{row.Rule}-inputs").Distinct().Order(), index[group.Key]);
    }

    [Fact]
    public void GeneratedGuideShowsTheInputsOfEachDocumentaryLimit()
    {
        var inputs = GuideInputs();
        var cast = inputs.Where(row => row.Rule == "BR-005").ToDictionary(row => row.Path);
        var budget = inputs.Where(row => row.Rule == "BR-006").ToDictionary(row => row.Path);
        Assert.Equal("IncreasedCasts", cast["AddedCredits"].Target);
        Assert.Equal(cast["AddedCredits"].Target, cast["RemovedCredits"].Target);
        Assert.Equal("AllCasts", cast["Settings.MaxActorsPerDocumentary"].Target);
        Assert.Equal("AllBudgets", budget["Settings.MaxDocumentaryBudget"].Target);
        Assert.DoesNotContain("Budgets", cast.Keys);
        Assert.DoesNotContain("AddedCredits", budget.Keys);
        Assert.Equal("DetailsIds", budget["Details"].Target);
        Assert.Equal("BudgetIds", budget["Budgets"].Target);
        Assert.Equal("CurrencyIds", budget["RenamedCurrencies"].Target);
        foreach (var path in new[] { "Added.For<MovieMetadata>()", "Genres", "RenamedGenres", "Added.For<Genre>()" })
        {
            Assert.Contains("BR-006", cast[path].Shared);
            Assert.Contains("BR-005", budget[path].Shared);
            Assert.Equal(cast[path].Target, budget[path].Target);
        }
        Assert.Equal("MovieIds", cast["Added.For<MovieMetadata>()"].Target);
        Assert.Equal("MovieIds", cast["Genres"].Target);
        Assert.Equal("GenreIds", cast["RenamedGenres"].Target);
        Assert.Equal("AddedGenres", cast["Added.For<Genre>()"].Target);
    }

    private sealed record GuideInput(string Rule, string Path, string Target, string[] Shared);
    private static readonly string Guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BusinessRules.html"));

    private static IEnumerable<XElement> TableRows(string id)
    {
        var start = Guide.IndexOf($"<table id=\"{id}\">", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing table {id}.");
        var end = Guide.IndexOf("</table>", start, StringComparison.Ordinal);
        return XElement.Parse(Guide[start..(end + "</table>".Length)]).Element("tbody")!.Elements("tr");
    }

    private static List<GuideInput> GuideInputs()
    {
        var inputs = new List<GuideInput>();
        foreach (var rule in SourceRules().Select(r => r.Attribute("id")!.Value))
        {
            var rows = TableRows($"{rule}-inputs");
            Assert.NotEmpty(rows);
            foreach (var row in rows)
            {
                var cells = row.Elements("td").ToArray();
                var shared = cells[1].Elements("a").Select(a =>
                {
                    Assert.Equal("#" + a.Value, (string?)a.Attribute("href"));
                    return a.Value;
                }).ToArray();
                inputs.Add(new(rule, row.Element("th")!.Value, cells[0].Value, shared));
            }
        }
        return inputs;
    }

    [Fact]
    public void EveryRuleIsIncludedInCore()
    {
        var xml = Path.ChangeExtension(typeof(MovieMetadata).Assembly.Location, ".xml");
        var compiled = XDocument.Load(xml).Descendants("businessRule");
        Assert.Equal(SourceRules().Select(r => (string?)r.Attribute("id")).Order(),
            compiled.Select(r => (string?)r.Attribute("id")).Order());
    }

    [Fact]
    public void EveryRuleExplainsItsEnforcement()
    {
        foreach (var rule in SourceRules())
        {
            var implementation = Assert.Single(rule.Elements("implementation"));
            Assert.False(string.IsNullOrWhiteSpace(implementation.Value),
                $"{rule.Attribute("id")?.Value} needs an implementation description.");
            var rationale = Assert.Single(rule.Elements("enforcementRationale"));
            Assert.False(string.IsNullOrWhiteSpace(rationale.Value),
                $"{rule.Attribute("id")?.Value} needs an enforcement rationale.");
            var scope = Assert.Single(rule.Elements("enforcementScope"));
            Assert.False(string.IsNullOrWhiteSpace(scope.Value),
                $"{rule.Attribute("id")?.Value} needs an enforcement scope.");
        }
    }

    [Fact]
    public void EdgeCaseLinksPointToScenariosInTheSameRule()
    {
        foreach (var rule in SourceRules())
        {
            var scenarios = rule.Elements("requiredTests").Elements("test")
                .Select(test => (string?)test.Attribute("id")).ToHashSet();
            foreach (var link in rule.Elements("edgeCase").Attributes("testCase"))
                Assert.True(scenarios.Contains(link.Value),
                    $"{rule.Attribute("id")?.Value} links an edge case to an unknown scenario {link.Value}.");
        }
    }

    [Fact]
    public void EveryRequiredScenarioHasAMatchingTest()
    {
        var required = RequiredScenarios();
        var covered = new HashSet<string>();
        foreach (var test in TestMethods())
        {
            var rules = Traits(test, "BusinessRule").ToArray();
            var cases = Traits(test, "TestCase").ToArray();
            if (rules.Length == 0 && cases.Length == 0) continue;

            var name = $"{test.DeclaringType!.Name}.{test.Name}";
            var type = Assert.Single(Traits(test.DeclaringType, "TestType").Concat(Traits(test, "TestType")));
            var linkedRules = new HashSet<string>();
            Assert.Distinct(cases);
            foreach (var id in cases)
            {
                Assert.True(required.TryGetValue(id, out var scenario), $"{name} references unknown case {id}.");
                Assert.True(rules.Contains(scenario.Rule), $"{name} must link {id} to {scenario.Rule}.");
                Assert.True(type == scenario.Type, $"{name} covers {id} as {type}, expected {scenario.Type}.");
                linkedRules.Add(scenario.Rule);
                covered.Add(id);
            }
            foreach (var rule in rules)
                Assert.True(linkedRules.Contains(rule), $"{name} needs a TestCase for {rule}.");
        }

        var missing = required.Keys.Except(covered).ToArray();
        Assert.True(missing.Length == 0, $"Missing tests for {string.Join(", ", missing)}.");
    }

    private static IEnumerable<XElement> SourceRules() =>
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "BusinessRules.xml")).Root!.Elements("businessRule");

    private static Dictionary<string, (string Rule, string Type)> RequiredScenarios()
    {
        var required = new Dictionary<string, (string Rule, string Type)>();
        foreach (var rule in SourceRules())
        {
            var ruleId = (string)rule.Attribute("id")!;
            var groups = rule.Elements("requiredTests").ToArray();
            Assert.NotEmpty(groups);
            Assert.Distinct(groups.Select(group => (string?)group.Attribute("type")));
            foreach (var group in groups)
            {
                var type = (string?)group.Attribute("type");
                Assert.False(string.IsNullOrWhiteSpace(type));
                Assert.NotEmpty(group.Elements("test"));
                foreach (var scenario in group.Elements("test"))
                {
                    var id = (string?)scenario.Attribute("id") ?? "";
                    Assert.Matches($"^{ruleId}-T[0-9]{{2,}}$", id);
                    Assert.False(string.IsNullOrWhiteSpace(scenario.Value), $"{id} needs an expected outcome.");
                    Assert.True(required.TryAdd(id, (ruleId, type)), $"Duplicate scenario ID {id}.");
                }
            }
        }
        return required;
    }

    [Fact]
    public void EveryDocumentedRuleHasACriticalTest()
    {
        var xml = Path.ChangeExtension(typeof(MovieMetadata).Assembly.Location, ".xml");
        var rules = XDocument.Load(xml).Descendants("businessRule")
            .Select(rule => (string?)rule.Attribute("id")).ToArray();
        Assert.NotEmpty(rules);
        Assert.All(rules, id => Assert.Matches(@"^BR-\d{3}$", id));
        Assert.Distinct(rules);

        var covered = new HashSet<string>();
        foreach (var test in TestMethods())
        {
            foreach (var id in Traits(test, "BusinessRule"))
            {
                var name = $"{test.DeclaringType!.Name}.{test.Name}";
                Assert.True(rules.Contains(id), $"{name} references unknown rule {id}.");
                Assert.True(test.GetCustomAttribute<FactAttribute>()!.Skip is null,
                    $"{name} is skipped but listed as covering {id}.");
                if (Priorities(test) is ["Critical"] &&
                    typeof(DatabaseFixture).IsAssignableFrom(test.DeclaringType) &&
                    test.DeclaringType.IsDefined(typeof(CriticalAssertsAttribute), inherit: true))
                    covered.Add(id);
            }
        }

        var missing = rules.Except(covered).ToArray();
        Assert.True(missing.Length == 0,
            $"Missing Critical tests using DatabaseFixture and [CriticalAsserts] for {string.Join(", ", missing)}.");
    }

    private static IEnumerable<MethodInfo> TestMethods() =>
        typeof(BusinessRuleCoverageTests).Assembly.GetTypes()
            .Where(type => type.IsVisible && !type.IsAbstract)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance |
                                                BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(method => method.IsDefined(typeof(FactAttribute)));

    private static string[] Priorities(MethodInfo test) =>
        Traits(test.DeclaringType!, "Priority").Concat(Traits(test, "Priority")).ToArray();

    private static IEnumerable<string> Traits(MemberInfo member, string key) =>
        member.CustomAttributes
            .Where(a => a.AttributeType == typeof(TraitAttribute) && (string?)a.ConstructorArguments[0].Value == key)
            .Select(a => (string)a.ConstructorArguments[1].Value!);
}
