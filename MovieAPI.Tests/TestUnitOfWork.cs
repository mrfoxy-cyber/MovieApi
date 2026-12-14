using System.Reflection;
using MovieAPI.Core.DomainContracts;

namespace MovieAPI.Tests;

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

public sealed class TestUnitOfWork : IUnitOfwork
{
    public IMovieRepository Movies { get; set; } = RepositoryStub.Unexpected<IMovieRepository>();
    public IActorRepository Actors { get; set; } = RepositoryStub.Unexpected<IActorRepository>();
    public IReviewRepository Reviews { get; set; } = RepositoryStub.Unexpected<IReviewRepository>();
    public IGenreRepository Genres { get; set; } = RepositoryStub.Unexpected<IGenreRepository>();
    public IPersonRepository Persons { get; set; } = RepositoryStub.Unexpected<IPersonRepository>();
    public IReportRepository Reports { get; set; } = RepositoryStub.Unexpected<IReportRepository>();
    public int SaveCalls { get; private set; }
    public bool PendingChanges { get; set; }
    public bool HasPendingChanges() => PendingChanges;
    public Func<Task<int>> Save { get; set; } = () => Task.FromResult(1);
    public bool InTransaction { get; private set; }
    public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action)
    {
        if (InTransaction) return await action();
        InTransaction = true;
        try { return await action(); }
        finally { InTransaction = false; }
    }

    public async Task<int> SaveChangesAsync()
    {
        SaveCalls++;
        var saved = await Save();
        PendingChanges = false;
        return saved;
    }
}
