namespace MovieAPI.Contracts.Services;

/// <summary>Runs a service write returning <c>Task&lt;ServiceResult&lt;T&gt;&gt;</c> in a transaction through the service proxy.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UnitOfWorkAttribute : Attribute
{
}
