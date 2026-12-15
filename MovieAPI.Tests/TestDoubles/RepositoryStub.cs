using System.Reflection;

namespace MovieAPI.Tests.TestDoubles;

// Every test supplies only the repository calls it expects. Other calls fail the test.
public class RepositoryStub : DispatchProxy
{
    private Func<string, object?[]?, object?> _handler = null!;

    public static T For<T>(Func<string, object?[]?, object?> handler) where T : class
    {
        var repository = Create<T, RepositoryStub>();
        ((RepositoryStub)(object)repository)._handler = handler;
        return repository;
    }

    public static T Unexpected<T>() where T : class => For<T>((name, _) =>
        throw new InvalidOperationException($"Unexpected repository call: {name}"));

    protected override object? Invoke(MethodInfo? method, object?[]? args) => _handler(method!.Name, args);
}
