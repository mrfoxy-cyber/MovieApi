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
    private string _outcome = "Completed";
    public long SaveCount { get; set; }
    public bool RequiresRollback { get; private set; }

    public ITransactionSteps OpenSteps() => TransactionLogInterceptor<ITransactionSteps>.Wrap(this, this);

    public async Task<IDbContextTransaction> BeginAsync()
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        _id = transaction.TransactionId;
        return transaction;
    }

    public async Task CommitAsync(IDbContextTransaction transaction)
    {
        await transaction.CommitAsync();
        _outcome = "Committed";
    }

    public async Task RollbackAsync(IDbContextTransaction transaction)
    {
        await transaction.RollbackAsync();
        _outcome = "RolledBack";
    }

    public void JoinCaller(IDbContextTransaction transaction)
    {
        _id = transaction.TransactionId;
        Write(PhaseLogger("Begin"), "Joined caller-owned transaction", "Begin", "Joined");
    }

    public void Joined() => Write(_log, "Nested write joined transaction", "NestedWrite", "Joined");

    public void RequireRollback(bool rejected)
    {
        RequiresRollback = true;
        Write(_log, rejected ? "Nested write rejected after saving" : "Nested write failed",
            "NestedWrite", "RollbackRequired");
    }

    public void CallerRetainsControl(bool accepted)
    {
        _outcome = accepted ? "PendingCommit" : "Rejected";
        Write(_log, "Caller retains transaction control", "CallerWrite", _outcome);
    }

    public void Retrying()
    {
        _outcome = "Retrying";
        Write(_log, "Retrying after SQL deadlock", "Deadlock", _outcome);
    }

    public void Failed(Exception error)
    {
        _outcome = "Failed";
        Write(_log, "Transaction failed", "Failure", _outcome, error: error);
    }

    public void Finished() =>
        Write(PhaseLogger("Attempt"), "Transaction attempt finished", "Attempt", _outcome,
            Stopwatch.GetElapsedTime(_start).TotalMilliseconds);

    public ILogger PhaseLogger(string phase) => factory.CreateLogger($"{Category}.{phase}");

    public void Completed(ILogger log, string sourceClass, string phase, double ms, object? result = null)
    {
        var title = phase switch
        {
            "Begin" => "Started serializable transaction",
            "Validation" => "Validated pending changes",
            "Flush" => "Flushed database changes",
            "PostSave" => "Completed post-save checks",
            "Commit" => "Committed transaction",
            "Rollback" => "Rolled back transaction",
            _ => "Completed transaction step"
        };
        Write(log, title, phase, "Succeeded", ms, sourceClass, result);
    }

    private void Write(ILogger log, string title, string operation, string outcome, double? ms = null,
        string sourceClass = nameof(TransactionAttempt), object? result = null, Exception? error = null)
    {
        if (!log.IsEnabled(LogLevel.Debug)) return;
        var entry = new OperationLog(title, "Transaction", sourceClass, operation, outcome, ms)
        {
            { "TransactionId", _id },
            { "Attempt", number }
        };
        if (operation == "Flush" && result is int count) entry.Add("EntryCount", count);
        if (operation == "Commit") entry.Add("SaveCount", SaveCount);
        if (error is not null) entry.Add("ExceptionType", error.GetType().Name);
        log.Log(LogLevel.Debug, new EventId(2000, "Transaction"), entry, null, OperationLog.Format);
    }
}
