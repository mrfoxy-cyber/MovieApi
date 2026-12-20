namespace MovieAPI.Contracts.Repositories;

public interface IMovieDetailFields
{
    string? Synopsis { get; }
    int? LanguageId { get; }
    decimal? BudgetAmount { get; }
    int? CurrencyId { get; }
}

/// <summary>MovieRepository receives the proposed movie through IMovieWrite. It can read the movie ID, metadata and detail fields, but cannot overwrite the cast, reviews or resolved display names through this interface.</summary>
public interface IMovieWrite : IMovieDetailFields
{
    int Id { get; }
    string Title { get; }
    int Year { get; }
    int Duration { get; }
    string? Country { get; }
    int DefaultMinimumAge { get; }
    IReadOnlyList<Core.Rules.CountryAge> AgeOverrides { get; }
    int? GenreId { get; }
}

public sealed record MovieDetailsWrite(string Synopsis, int LanguageId, decimal BudgetAmount, int CurrencyId);
public sealed record PersonWrite(string Name, string LastName, DateTime? BirthDate);
public sealed record ActorWrite(string Name, string LastName, DateTime? BirthDate = null, string? StageName = null);
public sealed record ReviewWrite(int ReviewerId, int Rating, string? Comment = null);
