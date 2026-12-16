using MovieAPI.Core.Models;

namespace MovieAPI.Contracts.Validation;

// Only written fields are supplied. A partial update may have no other values loaded.
public abstract record FieldWrite;
public sealed record TextLength(string Field, int Length, int Maximum) : FieldWrite;
public sealed record MovieTitle(string? Title) : FieldWrite;
public sealed record ReleaseYear(int Year, bool Creating) : FieldWrite;
public sealed record Duration(int Seconds) : FieldWrite;
public sealed record BudgetAmount(decimal Amount) : FieldWrite;
public sealed record ReviewRating(Rating Rating) : FieldWrite;
public enum TextField { Name, LastName, GenreName, Synopsis }
public sealed record RequiredText(TextField Field, string? Value) : FieldWrite;
