using MovieAPI.Core.Models;

namespace MovieAPI.Tests.Fixtures;

[FixtureFile("Persons.txt")]
internal sealed record PersonRow(string PersonKey, string Name, string LastName)
{
    public static IReadOnlyDictionary<string, Person> Index(IEnumerable<PersonRow> rows)
    {
        var people = new Dictionary<string, Person>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.PersonKey))
                throw new InvalidDataException("Persons.txt contains an empty PersonKey.");

            var person = new Person { Name = row.Name, LastName = row.LastName };
            if (!people.TryAdd(row.PersonKey, person))
                throw new InvalidDataException($"Persons.txt contains duplicate PersonKey '{row.PersonKey}'.");
        }
        return people;
    }
}

[FixtureFile("Reviews.txt")]
internal sealed record ReviewRow(string ReviewKey, Rating Rating, string Comment)
{
    public Review CreateReview(Person reviewer) =>
        new() { Reviewer = reviewer, Rating = Rating, Comment = Comment };
}

[FixtureFile("ReviewPairs.txt")]
internal sealed record ReviewPair(string Dataset, string ReviewKey, string PersonKey);

[FixtureFile("Movies.txt")]
internal sealed record MovieRow(string MovieKey, string Title, int Year, int Duration, string Country,
    string Genre, string Language, decimal BudgetAmount, string Currency, string Synopsis);

[FixtureFile("MovieDatasets.txt")]
internal sealed record MovieDatasetRow(string Dataset, string MovieKey, string ReviewDataset, int ReviewCount);

[FixtureFile("MovieCast.txt")]
internal sealed record MovieCastRow(string MovieKey, string PersonKey);
