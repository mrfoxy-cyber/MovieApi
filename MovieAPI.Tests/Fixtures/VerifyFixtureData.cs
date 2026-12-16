using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using MovieAPI.Data.Repositories;
using Xunit;
using Xunit.Sdk;

namespace MovieAPI.Tests.Fixtures;

[AttributeUsage(AttributeTargets.Class)]
public sealed class VerifyFixtureDataAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SkipNameForAttribute(string personKey) : BeforeAfterTestAttribute
{
    // Keep the key local to the running test, including across awaits and parallel tests.
    private static readonly AsyncLocal<string?> Current = new();
    internal static string? PersonKey => Current.Value;

    public override void Before(MethodInfo methodUnderTest) => Current.Value = personKey;
    public override void After(MethodInfo methodUnderTest) => Current.Value = null;
}

internal sealed class FixtureDataChecks(Person? allowedRename)
{
    private static readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, PersonRow> people = FixtureReader.Load<PersonRow>()
        .ToDictionary(row => row.PersonKey, Keys);
    private readonly Dictionary<string, ReviewRow> reviews = FixtureReader.Load<ReviewRow>()
        .ToDictionary(row => row.ReviewKey, Keys);
    private readonly ILookup<string, MovieCastRow> cast = FixtureReader.Load<MovieCastRow>()
        .ToLookup(row => row.MovieKey, Keys);
    private readonly ILookup<string, ReviewPair> pairs = FixtureReader.Load<ReviewPair>()
        .OrderBy(row => row.ReviewKey, Keys).ThenBy(row => row.PersonKey, Keys)
        .ToLookup(row => row.Dataset, Keys);
    private readonly List<MovieSnapshot> snapshots = [];
    private readonly List<(EntityEntry Entry, PropertyValues Original)> seededRows = [];

    public void Remember(IEnumerable<EntityEntry> added)
    {
        foreach (var entry in added)
            seededRows.Add((entry, entry.CurrentValues.Clone()));
    }

    private async Task VerifySeededRowsAsync()
    {
        foreach (var (entry, original) in seededRows)
        {
            // Read the stored values even when the test changed its tracked objects.
            var stored = await entry.GetDatabaseValuesAsync();
            var key = string.Join(", ", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => original[p]));
            var label = $"{entry.Metadata.ClrType.Name} ({key})";
            Assert.True(stored is not null, $"Missing fixture row {label}.");
            foreach (var property in original.Properties)
            {
                if (ReferenceEquals(entry.Entity, allowedRename) &&
                    property.Name is nameof(Person.Name) or nameof(Person.LastName))
                    continue;

                Assert.True(Equals(original[property], stored[property]),
                    $"Changed {label}.{property.Name}. Expected '{original[property]}', found '{stored[property]}'.");
            }
        }
    }

    public void CaptureDataset(string dataset, IReadOnlyList<MovieMetadata> movies)
    {
        var rows = FixtureReader.Load<MovieDatasetRow>()
            .Where(row => Keys.Equals(row.Dataset, dataset))
            .OrderBy(row => row.MovieKey, Keys).Take(movies.Count).ToArray();
        Assert.Equal(rows.Length, movies.Count);
        for (var i = 0; i < rows.Length; i++)
            Capture(movies[i], rows[i].MovieKey, rows[i].ReviewDataset, rows[i].ReviewCount);
    }

    public void Capture(MovieMetadata movie, string? movieKey, string reviewDataset, int? reviewCount)
    {
        // Check the seed against the source files before recording SQL Server's generated IDs.
        var expectedCast = cast[movieKey ?? ""].Select(role => people[role.PersonKey])
            .Select(person => new ActorFields(person.Name, person.LastName, null, null)).ToArray();
        var expectedReviews = pairs[reviewDataset].Take(reviewCount ?? int.MaxValue).Select(pair =>
        {
            var reviewer = people[pair.PersonKey];
            var review = reviews[pair.ReviewKey];
            return new ReviewFields($"{reviewer.Name} {reviewer.LastName}", (int)review.Rating, review.Comment);
        }).ToArray();

        var actors = movie.Actors.Select(a => new CastMember(a.Id, a.Person.Id,
            new ActorFields(a.Person.Name, a.Person.LastName, a.StageName,
                a.Person.BirthDate == default ? null : a.Person.BirthDate))).OrderBy(a => a.Id).ToArray();
        var entries = movie.Reviews.Select(r => new ReviewEntry(r.Id, r.ReviewerId,
            new ReviewFields($"{r.Reviewer.Name} {r.Reviewer.LastName}", (int)r.Rating, r.Comment)))
            .OrderBy(r => r.Id).ToArray();

        Assert.Equivalent(expectedCast, actors.Select(a => a.Fields).ToArray(), strict: true);
        Assert.Equivalent(expectedReviews, entries.Select(r => r.Fields).ToArray(), strict: true);
        snapshots.Add(new MovieSnapshot(movie.Id, movie.Title, actors, entries));
    }

    public async Task VerifyAsync(MovieContext context)
    {
        if (snapshots.Count > 0) await VerifyMoviesAsync(context);
        await VerifySeededRowsAsync();
    }

    private async Task VerifyMoviesAsync(MovieContext context)
    {
        var renamed = allowedRename is null ? null : await context.Set<Person>().FindAsync(allowedRename.Id);
        // The DTOs expose names. Check the underlying person IDs too, even for identical names.
        var actorPeople = await context.Actor.Select(a => new { a.Id, PersonId = a.Person.Id })
            .ToDictionaryAsync(a => a.Id, a => a.PersonId);
        var reviewPeople = await context.Review.Select(r => new { r.Id, r.ReviewerId })
            .ToDictionaryAsync(r => r.Id, r => r.ReviewerId);
        var repository = TestPersistence.Movies(context);
        foreach (var snapshot in snapshots)
        {
            var movie = await repository.GetDetailsAsync(snapshot.Id);
            Assert.True(movie is not null, $"Missing movie '{snapshot.Title}' (ID {snapshot.Id}).");
            snapshot.Verify(movie, actorPeople, reviewPeople, renamed);
        }
    }

    private sealed record ActorFields(string Name, string LastName, string? StageName, DateTime? BirthDate);
    private sealed record ReviewFields(string ReviewerName, int Rating, string? Comment);
    private sealed record CastMember(int Id, int PersonId, ActorFields Fields);
    private sealed record ReviewEntry(int Id, int ReviewerId, ReviewFields Fields);

    private sealed record MovieSnapshot(int Id, string Title, CastMember[] Actors, ReviewEntry[] Reviews)
    {
        public void Verify(MovieDTO movie, IReadOnlyDictionary<int, int> actorPeople,
            IReadOnlyDictionary<int, int> reviewPeople, Person? renamed)
        {
            var actors = movie.Actors.Select(a => new CastMember(a.Id, actorPeople.GetValueOrDefault(a.Id),
                new ActorFields(a.Name, a.LastName, a.StageName, a.BirthDate))).OrderBy(a => a.Id).ToArray();
            var reviews = movie.Reviews.Select(r => new ReviewEntry(r.Id, reviewPeople.GetValueOrDefault(r.Id),
                new ReviewFields(r.ReviewerName, r.Rating, r.Comment))).OrderBy(r => r.Id).ToArray();

            Assert.Equal(Id, movie.Id);
            // A permitted rename must still appear correctly in both API projections.
            var expectedActors = Actors;
            var expectedReviews = Reviews;
            if (renamed is not null)
            {
                expectedActors = Actors.Select(a => a.PersonId != renamed.Id ? a : a with
                {
                    Fields = a.Fields with { Name = renamed.Name, LastName = renamed.LastName }
                }).ToArray();
                expectedReviews = Reviews.Select(r => r.ReviewerId != renamed.Id ? r : r with
                {
                    Fields = r.Fields with { ReviewerName = $"{renamed.Name} {renamed.LastName}" }
                }).ToArray();
            }
            Compare("actors", expectedActors, actors);
            Compare("reviews", expectedReviews, reviews);
        }

        private void Compare<T>(string relationship, T[] expected, T[] actual)
        {
            if (expected.SequenceEqual(actual)) return;
            throw new XunitException($"Unexpected {relationship} for '{Title}' (ID {Id}). Expected {expected.Length}, found {actual.Length}.\n" +
                $"Missing or changed: {string.Join(", ", expected.Except(actual))}\n" +
                $"Unexpected or changed: {string.Join(", ", actual.Except(expected))}");
        }
    }
}
