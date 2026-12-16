namespace MovieAPI.Contracts.DTOs;

// Absence means "leave unchanged". A supplied replacement can explicitly clear a nullable value.
public sealed record Replacement<T>(T Value);

public sealed record MoviePatch
{
    public Replacement<string>? Title { get; init; }
    public Replacement<int>? Year { get; init; }
    public Replacement<int>? Duration { get; init; }
    public Replacement<string?>? Country { get; init; }
    public Replacement<string?>? Genre { get; init; }
    public Replacement<int?>? GenreId { get; init; }
    public Replacement<string?>? Synopsis { get; init; }
    public Replacement<int?>? LanguageId { get; init; }
    public Replacement<int?>? CurrencyId { get; init; }
    public Replacement<decimal?>? BudgetAmount { get; init; }
    public bool ChangesDetails => Synopsis != null || LanguageId != null || CurrencyId != null || BudgetAmount != null;

    // Defer reporting invalid input until after the resource lookup, preserving missing-movie precedence.
    public string? InputError { get; init; }
}
