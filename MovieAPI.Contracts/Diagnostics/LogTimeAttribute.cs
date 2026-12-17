namespace MovieAPI.Contracts.Diagnostics;

/// <summary>Time a controller, action, or transaction step. Optionally supply a stable operation name.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LogTimeAttribute(string? phase = null) : Attribute
{
    public string? Phase { get; } = phase;
}
