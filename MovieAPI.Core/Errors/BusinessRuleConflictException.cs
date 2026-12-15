namespace MovieAPI.Core.Errors;

/// <summary>A database rule rejected a write after service validation.</summary>
public sealed class BusinessRuleConflictException(string message, Exception innerException, string? field = null)
    : Exception(message, innerException)
{
    public string? Field { get; } = field;
}
