using System.Data;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Diagnostics;

namespace MovieAPI.Data.Transactions;

internal interface ITransactionSteps
{
    [LogTime]
    Task<IDbContextTransaction> BeginAsync();

    [LogTime]
    Task CommitAsync(IDbContextTransaction transaction);

    [LogTime]
    Task RollbackAsync(IDbContextTransaction transaction);
}

/// <summary>One attempt owns the transaction ID, save count and rollback decision across nested writes.</summary>
internal sealed class TransactionAttempt(DbContext context, ILoggerFactory factory, int number) : ITransactionSteps
{
    private const string Category = "MovieAPI.Data.Transactions";
    private readonly ILogger _log = factory.CreateLogger(Category);
    private readonly long _start = Stopwatch.GetTimestamp();
    private Guid? _id;
    public long SaveCount { get; set; }
    public bool RequiresRollback { get; private set; }

    public ITransactionSteps OpenSteps() => TransactionLogInterceptor<ITransactionSteps>.Wrap(this, this);

    public async Task<IDbContextTransaction> BeginAsync()
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        _id = transaction.TransactionId;
        return transaction;
    }

    public Task CommitAsync(IDbContextTransaction transaction) => transaction.CommitAsync();
    public Task RollbackAsync(IDbContextTransaction transaction) => transaction.RollbackAsync();

    public void JoinCaller(IDbContextTransaction transaction)
    {
        _id = transaction.TransactionId;
        PhaseLogger("Begin").LogDebug("Joined caller-owned transaction {TransactionId}", _id);
    }

    public void Joined() => _log.LogDebug("Joining transaction {TransactionId} for a nested write", _id);

    public void RequireRollback(bool rejected)
    {
        RequiresRollback = true;
        if (rejected)
            _log.LogDebug("Nested write rejected after saving. Transaction {TransactionId} requires rollback", _id);
        else
            _log.LogDebug("Transaction {TransactionId} requires rollback after a nested write failed", _id);
    }

    public void CallerRetainsControl(bool accepted)
    {
        if (accepted)
            _log.LogDebug("Write completed. Caller controls commit of transaction {TransactionId}", _id);
        else
            _log.LogDebug("Write rejected before saving. Caller-owned transaction {TransactionId} remains open", _id);
    }

    public void Retrying() =>
        _log.LogDebug("SQL Server rolled back transaction {TransactionId} after a deadlock. Retrying on attempt {Attempt}",
            _id, number + 1);

    public void Failed(Exception error) =>
        _log.LogDebug("Transaction {TransactionId} failed with {ExceptionType} on attempt {Attempt}",
            _id, error.GetType().Name, number);

    public void Finished() =>
        PhaseLogger("Attempt").LogDebug("Transaction {TransactionId} attempt {Attempt} took {AttemptMs:F2} ms in total",
            _id, number, Stopwatch.GetElapsedTime(_start).TotalMilliseconds);

    public ILogger PhaseLogger(string phase) => factory.CreateLogger($"{Category}.{phase}");

    // Keep the structured fields used by existing logs. New phases get a safe default without arguments or results.
    public void Completed(ILogger log, string phase, double ms, object? result = null)
    {
        switch (phase)
        {
            case "Begin":
                log.LogDebug("Started serializable transaction {TransactionId} in {BeginMs:F2} ms on attempt {Attempt}",
                    _id, ms, number);
                break;
            case "Validation":
                log.LogDebug("Validated pending changes in transaction {TransactionId} in {ValidationMs:F2} ms", _id, ms);
                break;
            case "Flush" when result is int count:
                log.LogDebug("Transaction {TransactionId} flushed changes in {FlushMs:F2} ms. Entries saved: {EntryCount}",
                    _id, ms, count);
                break;
            case "PostSave":
                log.LogDebug("Completed post-save checks in transaction {TransactionId} in {PostSaveMs:F2} ms", _id, ms);
                break;
            case "Commit":
                log.LogDebug("Committed transaction {TransactionId} in {CommitMs:F2} ms. Save count: {SaveCount}",
                    _id, ms, SaveCount);
                break;
            case "Rollback":
                log.LogDebug("Rolled back transaction {TransactionId} in {RollbackMs:F2} ms", _id, ms);
                break;
            default:
                log.LogDebug("Transaction {TransactionId} completed {Phase} in {ElapsedMs:F2} ms", _id, phase, ms);
                break;
        }
    }
}
