using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MovieAPI.Data.Transactions;

/// <summary>Manage serializable SQL Server transactions for a single EF Core context.</summary>
public abstract class TransactionalUnitOfWork<TContext>(
    TContext context, ILoggerFactory? loggerFactory = null) where TContext : DbContext
{
    // All saves in one callback report to one owner, even across separate trackers.
    private TransactionalUnitOfWork<TContext>? _owner;
    private TransactionAttempt? _attempt;

    protected TContext Context { get; } = context;
    protected ILoggerFactory LoggerFactory { get; } = loggerFactory ?? NullLoggerFactory.Instance;
    private protected TransactionAttempt Attempt => _owner?._attempt
        ?? throw new InvalidOperationException("The operation requires an active write attempt.");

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
            var saved = await Context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            Attempt.SaveCount++;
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
        if (Attempt.RequiresRollback || Context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The operation requires rollback. No further writes can commit.");
    }

    /// <summary>Joined writes share the outer operation. A failed save or verification prevents further writes and forces rollback when the operation ends.</summary>
    protected async Task<T> RunWriteAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        if (_owner is not { } owner)
            return await RunInTransactionAsync(action, maxDeadlockRetries, accept);

        owner.EnsureWritable();
        Attempt.Joined();
        // A review edit and its archive updates must succeed together. Consider a savepoint
        // here only if a batch needs to keep earlier saves when this operation fails.
        var before = Attempt.SaveCount;
        try
        {
            var result = await action();
            if (accept is not null && !accept(result))
            {
                Context.ChangeTracker.Clear();
                if (Attempt.SaveCount != before)
                    Attempt.RequireRollback(rejected: true);
            }
            return result;
        }
        catch
        {
            Attempt.RequireRollback(rejected: false);
            Context.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>One operation owns the commit decision. It starts a serializable transaction unless the caller supplied one. Only the caller can commit a supplied transaction.</summary>
    /// <remarks>On SQL Server error 1205 the transaction owner can replay the full operation up to the configured retry limit. It clears tracked changes after each failure. A standalone save cannot reconstruct the caller’s earlier work, so it does not retry. Keep external side effects outside a retried operation.</remarks>
    private async Task<T> RunInTransactionAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        using var fallback = Activity.Current is null ? new Activity("MovieAPI.Transaction").Start() : null;
        var existing = Context.Database.CurrentTransaction;
        for (var attempt = 0; ; attempt++)
        {
            var current = new TransactionAttempt(Context, LoggerFactory, attempt + 1);
            var steps = current.OpenSteps();
            try
            {
                // Keep the rows and ranges read by the operation stable until commit.
                await using var opened = existing is null ? await steps.BeginAsync() : null;
                if (existing is not null) current.JoinCaller(existing);
                _owner = this;
                _attempt = current;
                var result = await action();

                if (accept is not null && !accept(result))
                {
                    Context.ChangeTracker.Clear();
                    // A simple rejection before saving can leave an external transaction open.
                    if (opened is not null || current.RequiresRollback || current.SaveCount > 0)
                        await steps.RollbackAsync(opened ?? existing!);
                    else
                        current.CallerRetainsControl(accepted: false);
                }
                else
                {
                    EnsureWritable();
                    if (opened is not null)
                        await steps.CommitAsync(opened);
                    else
                        current.CallerRetainsControl(accepted: true);
                }
                return result;
            }
            catch (Exception ex) when (existing is null && attempt < maxDeadlockRetries &&
                ex.GetBaseException() is SqlException { Number: 1205 })
            {
                // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                current.Retrying();
                Context.ChangeTracker.Clear();
            }
            catch (Exception ex)
            {
                current.Failed(ex);
                Context.ChangeTracker.Clear();
                // Disposal handles our own transaction. An external caller could otherwise
                // catch this exception and commit rows that failed verification.
                if (existing?.GetDbTransaction().Connection is not null)
                    await steps.RollbackAsync(existing);
                if (MapTransactionError(ex) is { } mapped)
                    throw mapped;
                throw;
            }
            finally
            {
                _owner = null;
                _attempt = null;
                if (existing is null || Context.Database.CurrentTransaction is null)
                    OnTransactionReset();
                current.Finished();
            }

            // Only a retryable deadlock reaches this point. Exclude the wait from both attempts.
            await Task.Delay(Random.Shared.Next(20, 100));
        }
    }
}
