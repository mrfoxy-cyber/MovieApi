using System.Reflection;
using MovieAPI.Core.Snapshots;
using Xunit;

namespace MovieAPI.Tests.BusinessRules;

[Trait("Priority", "High")]
public class MovieSnapshotTests
{
    [Fact]
    public void SnapshotsRejectIncompleteValuesButAllowBusinessRuleViolations()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MovieLimitSnapshot(0, "Drama", 0, null));
        Assert.Throws<ArgumentException>(() => new MovieLimitSnapshot(1, " ", 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MovieLimitSnapshot(1, "Drama", -1, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MovieBudgetSnapshot(-1, "EUR"));
        Assert.Throws<ArgumentException>(() => new MovieBudgetSnapshot(0, ""));
        Assert.Throws<ArgumentNullException>(() => new MovieBudgetSnapshot(0, null!));

        Assert.Null(new MovieLimitSnapshot(1, "Drama", 0, null).Budget);
        var budget = new MovieBudgetSnapshot(1_000_001m, "SEK");
        var movie = new MovieLimitSnapshot(1, "Documentary", 11, budget);
        Assert.Equal(11, movie.CastSize);
        Assert.Equal(budget, movie.Budget);
    }

    [Fact]
    public void SnapshotsCannotRetainMutableEntitiesOrCollections()
    {
        var core = typeof(MovieLimitSnapshot);
        var snapshots = core.Assembly.GetTypes().Where(t => t.IsPublic && t.Namespace == core.Namespace);
        Type[] allowed = [typeof(int), typeof(int?), typeof(bool), typeof(string), typeof(decimal), typeof(MovieBudgetSnapshot)];
        Assert.NotEmpty(snapshots);
        foreach (var type in snapshots)
        {
            Assert.True(type.IsSealed, type.Name);
            foreach (var property in type.GetProperties())
                Assert.Null(property.SetMethod);
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                Assert.True(field.IsInitOnly, $"{type.Name}.{field.Name}");
                Assert.Contains(field.FieldType, allowed);
            }
        }
    }
}
