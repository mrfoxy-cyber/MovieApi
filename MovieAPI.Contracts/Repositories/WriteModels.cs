using MovieAPI.Core.Validation;

namespace MovieAPI.Contracts.Repositories;

// Only persistent fields are visible to the writer. Resolved names, cast and reviews are read projections.
public interface IMovieWrite : IMovieDetailFields
{
    int Id { get; }
    string Title { get; }
    int Year { get; }
    int Duration { get; }
    string? Country { get; }
    int? GenreId { get; }
}

public sealed record MovieDetailsWrite(string Synopsis, int LanguageId, decimal BudgetAmount, int CurrencyId);
public sealed record PersonWrite(string Name, string LastName, DateTime? BirthDate);
public sealed record ActorWrite(string Name, string LastName, DateTime? BirthDate = null, string? StageName = null);
public sealed record ReviewWrite(int ReviewerId, int Rating, string? Comment = null);
