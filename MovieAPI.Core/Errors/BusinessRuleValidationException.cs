namespace MovieAPI.Core.Errors;

/// <summary>A proposed write violates a rule on a specific input field.</summary>
public sealed class BusinessRuleValidationException(string message, string field) : Exception(message)
{
    public string Field { get; } = field;
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }
}
