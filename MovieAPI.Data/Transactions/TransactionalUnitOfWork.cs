using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MovieAPI.Data.Transactions;

/// <summary>Manage serializable SQL Server transactions for a single EF Core context.</summary>
public abstract class TransactionalUnitOfWork<TContext>(
    TContext context, ILogger<TransactionalUnitOfWork<TContext>>? logger = null) where TContext : DbContext
{
    // All saves in one callback report to one owner, even across separate trackers.
    private TransactionalUnitOfWork<TContext>? _owner;
    private bool _rollbackOnly;
    private long _flushCount;

    protected TContext Context { get; } = context;
    protected ILogger<TransactionalUnitOfWork<TContext>> Logger { get; } =
        logger ?? NullLogger<TransactionalUnitOfWork<TContext>>.Instance;
    protected Guid? TransactionId => (_owner ?? this).Context.Database.CurrentTransaction?.TransactionId;
    protected static double ElapsedMs(long start) => Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    protected abstract void OnTransactionReset();
    protected abstract Exception? MapTransactionError(Exception error);

    /// <summary>Write pending rows while retaining original values for checks before commit.</summary>
    protected async Task<int> FlushAsync()
    {
        var owner = _owner ?? throw new InvalidOperationException("Saving requires an active write operation.");
        owner.EnsureWritable();
        var database = Context.Database;
        var previous = database.AutoSavepointsEnabled;
        database.AutoSavepointsEnabled = false;
        try
        {
            var start = Stopwatch.GetTimestamp();
            var saved = await Context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            owner._flushCount++;
            Logger.LogDebug("Transaction {TransactionId} flushed changes in {FlushMs:F2} ms. Entries saved: {EntryCount}",
                TransactionId, ElapsedMs(start), saved);
            return saved;
        }
        finally { database.AutoSavepointsEnabled = previous; }
    }

    /// <summary>Stage work on a fresh context while sharing an existing transaction.</summary>
    protected async Task<T> RunIsolatedWriteAsync<TWork, T>(
        Func<TContext> createScope, Func<TContext, TWork> createWork, Func<TWork, Task<T>> action)
        where TWork : TransactionalUnitOfWork<TContext>
    {
        _owner?.EnsureWritable();
        await using var scope = createScope();
        var transaction = Context.Database.CurrentTransaction;
        if (transaction is not null)
        {
            scope.Database.SetDbConnection(Context.Database.GetDbConnection());
            await scope.Database.UseTransactionAsync(transaction.GetDbTransaction());
        }

        var isolated = createWork(scope);
        isolated._owner = _owner;
        try { return await action(isolated); }
        finally
        {
            isolated._owner = null;
            OnTransactionReset();
            // A rollback on the separate tracker also ends the caller's SQL transaction.
            if (transaction is not null && transaction.GetDbTransaction().Connection is null)
                await Context.Database.UseTransactionAsync(null);
        }
    }

    private void EnsureWritable()
    {
        if (_rollbackOnly || Context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The operation requires rollback. No further writes can commit.");
    }

    /// <summary>Joined writes share the outer operation. A failed save or verification prevents further writes and forces rollback when the operation ends.</summary>
    protected async Task<T> RunWriteAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        if (_owner is not { } owner)
            return await RunInTransactionAsync(action, maxDeadlockRetries, accept);

        owner.EnsureWritable();
        var transactionId = TransactionId;
        Logger.LogDebug("Joining transaction {TransactionId} for a nested write", transactionId);
        // A review edit and its archive updates must succeed together. Consider a savepoint
        // here only if a batch needs to keep earlier saves when this operation fails.
        var before = owner._flushCount;
        try
        {
            var result = await action();
            if (accept is not null && !accept(result))
            {
                Context.ChangeTracker.Clear();
                if (owner._flushCount != before)
                {
                    owner._rollbackOnly = true;
                    Logger.LogDebug("Nested write rejected after saving. Transaction {TransactionId} requires rollback", transactionId);
                }
            }
            return result;
        }
        catch
        {
            owner._rollbackOnly = true;
            Logger.LogDebug("Transaction {TransactionId} requires rollback after a nested write failed", transactionId);
            Context.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>One operation owns the commit decision. It starts a serializable transaction unless the caller supplied one. Only the caller can commit a supplied transaction.</summary>
    /// <remarks>On SQL Server error 1205 the transaction owner can replay the full operation up to the configured retry limit. It clears tracked changes after each failure. A standalone save cannot reconstruct the caller’s earlier work, so it does not retry. Keep external side effects outside a retried operation.</remarks>
    private async Task<T> RunInTransactionAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        var existing = Context.Database.CurrentTransaction;
        for (var attempt = 0; ; attempt++)
        {
            var transactionId = existing?.TransactionId;
            var attemptStart = Stopwatch.GetTimestamp();
            try
            {
                // Keep the rows and ranges read by the operation stable until commit.
                await using var opened = existing is null
                    ? await Context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                    : null;
                _owner = this;
                transactionId = TransactionId;
                if (opened is not null)
                    Logger.LogDebug("Started serializable transaction {TransactionId} in {BeginMs:F2} ms on attempt {Attempt}",
                        transactionId, ElapsedMs(attemptStart), attempt + 1);
                else
                    Logger.LogDebug("Joined caller-owned transaction {TransactionId}", transactionId);
                var result = await action();

                if (accept is not null && !accept(result))
                {
                    Context.ChangeTracker.Clear();
                    // A simple rejection before saving can leave an external transaction open.
                    if (opened is not null || _rollbackOnly || _flushCount > 0)
                    {
                        var rollbackStart = Stopwatch.GetTimestamp();
                        await (opened ?? existing!).RollbackAsync();
                        Logger.LogDebug("Rolled back transaction {TransactionId} in {RollbackMs:F2} ms because the write was rejected",
                            transactionId, ElapsedMs(rollbackStart));
                    }
                    else
                        Logger.LogDebug("Write rejected before saving. Caller-owned transaction {TransactionId} remains open", transactionId);
                }
                else
                {
                    EnsureWritable();
                    if (opened is not null)
                    {
                        var commitStart = Stopwatch.GetTimestamp();
                        await opened.CommitAsync();
                        Logger.LogDebug("Committed transaction {TransactionId} in {CommitMs:F2} ms. Save count: {SaveCount}",
                            transactionId, ElapsedMs(commitStart), _flushCount);
                    }
                    else
                        Logger.LogDebug("Write completed. Caller controls commit of transaction {TransactionId}", transactionId);
                }
                return result;
            }
            catch (Exception ex) when (existing is null && attempt < maxDeadlockRetries &&
                ex.GetBaseException() is SqlException { Number: 1205 })
            {
                // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                Logger.LogDebug("SQL Server rolled back transaction {TransactionId} after a deadlock. Retrying on attempt {Attempt}",
                    transactionId, attempt + 2);
                Context.ChangeTracker.Clear();
            }
            catch (Exception ex)
            {
                Logger.LogDebug("Transaction {TransactionId} failed with {ExceptionType} on attempt {Attempt}",
                    transactionId, ex.GetType().Name, attempt + 1);
                Context.ChangeTracker.Clear();
                // Disposal handles our own transaction. An external caller could otherwise
                // catch this exception and commit rows that failed verification.
                if (existing?.GetDbTransaction().Connection is not null)
                {
                    var rollbackStart = Stopwatch.GetTimestamp();
                    await existing.RollbackAsync();
                    Logger.LogDebug("Rolled back caller-owned transaction {TransactionId} in {RollbackMs:F2} ms",
                        transactionId, ElapsedMs(rollbackStart));
                }
                if (MapTransactionError(ex) is { } mapped)
                    throw mapped;
                throw;
            }
            finally
            {
                _owner = null;
                _rollbackOnly = false;
                _flushCount = 0;
                if (existing is null || Context.Database.CurrentTransaction is null)
                    OnTransactionReset();
                if (Logger.IsEnabled(LogLevel.Debug))
                    Logger.LogDebug("Transaction {TransactionId} attempt {Attempt} took {AttemptMs:F2} ms in total",
                        transactionId, attempt + 1, ElapsedMs(attemptStart));
            }

            // Only a retryable deadlock reaches this point. Exclude the wait from both attempts.
            await Task.Delay(Random.Shared.Next(20, 100));
        }
    }
}
