using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Models;

namespace MovieAPI.Tests.TestDoubles;

public sealed class TestUnitOfWork : IUnitOfwork
{
    public IMovieRepository Movies { get; set; } = RepositoryStub.Unexpected<IMovieRepository>();
    public IActorRepository Actors { get; set; } = RepositoryStub.Unexpected<IActorRepository>();
    public IReviewRepository Reviews { get; set; } = RepositoryStub.Unexpected<IReviewRepository>();
    public IGenreRepository Genres { get; set; } = RepositoryStub.Unexpected<IGenreRepository>();
    public IPersonRepository Persons { get; set; } = RepositoryStub.Unexpected<IPersonRepository>();
    public IReportRepository Reports { get; set; } = RepositoryStub.Unexpected<IReportRepository>();
    public Task<BusinessRuleSettings> GetBusinessRuleSettingsAsync() => Task.FromResult(new BusinessRuleSettings
    {
        Id = 1, MaxReviewsPerMovie = 10, MaxActorsPerDocumentary = 10,
        MaxDocumentaryBudget = 1_000_000m, MinMovieBudget = 0m
    });

    public int SaveCalls { get; private set; }
    public Task RefreshActiveReviewsAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This test double does not run manual refreshes.");
    public Task<TimeSpan> RunScheduledReviewRefreshAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This test double does not run scheduled refreshes.");
    public bool PendingChanges { get; set; }
    public bool HasPendingChanges() => PendingChanges;
    public Func<Task<int>> Save { get; set; } = () => Task.FromResult(1);
    public bool InTransaction { get; private set; }
    public Task<ServiceResult<T>> ExecuteWriteAsync<T>(Func<IUnitOfwork, Task<ServiceResult<T>>> action) =>
        ExecuteInTransactionAsync(() => action(this));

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
