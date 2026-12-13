namespace MovieAPI.Contracts.Services;

/// <summary>Runs a Task&lt;bool&gt; operation in a transaction and saves when it returns true.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UnitOfWorkAttribute : Attribute;
