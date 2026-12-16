using MovieAPI.Data.Extensions;
using Xunit;

namespace MovieAPI.Tests.Repositories;

[Trait("Priority", "High")]
public class QueryableExtensionsTests
{
    [Fact]
    public void WhereAnyWithNoRulesMatchesNothing()
    {
        var movies = new[] { "Up", "Alien" }.AsQueryable();

        Assert.Empty(movies.WhereAny(title => title.Length, []));
    }

    [Fact]
    public void WhereAnyReturnsEachMatchingRowOnceAcrossThreeRules()
    {
        var movies = new[] { "Up", "Her", "Jaws", "Alien", "Psycho" }.AsQueryable();

        var matches = movies.WhereAny(title => title.Length,
            [length => length < 4, length => length == 4, length => length % 2 == 1]);

        Assert.Equal(["Up", "Her", "Jaws", "Alien"], matches.ToArray());
    }
}
