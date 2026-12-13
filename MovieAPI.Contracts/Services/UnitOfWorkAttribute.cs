namespace MovieAPI.Contracts.Services;

/// <summary>Runs a service write in a transaction and saves successful changes.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UnitOfWorkAttribute : Attribute
{
}
