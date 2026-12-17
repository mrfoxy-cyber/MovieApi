using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MovieAPI.Data.Transactions;

/// <summary>Manage serializable SQL Server transactions for a single EF Core context.</summary>
public abstract class TransactionalUnitOfWork<TContext>(TContext context) where TContext : DbContext
{
    // All saves in one callback report to one owner, even across separate trackers.
    private TransactionalUnitOfWork<TContext>? _owner;
    private bool _rollbackOnly;
    private long _flushCount;

    protected TContext Context { get; } = context;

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
            owner._flushCount++;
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
                    owner._rollbackOnly = true;
            }
            return result;
        }
        catch
        {
            owner._rollbackOnly = true;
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
            try
            {
                // Keep the rows and ranges read by the operation stable until commit.
                await using var opened = existing is null
                    ? await Context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                    : null;
                _owner = this;
                var result = await action();

                if (accept is not null && !accept(result))
                {
                    Context.ChangeTracker.Clear();
                    // A simple rejection before saving can leave an external transaction open.
                    if (opened is not null || _rollbackOnly || _flushCount > 0)
                        await (opened ?? existing!).RollbackAsync();
                }
                else
                {
                    EnsureWritable();
                    if (opened is not null) await opened.CommitAsync();
                }
                return result;
            }
            catch (Exception ex) when (existing is null && attempt < maxDeadlockRetries &&
                ex.GetBaseException() is SqlException { Number: 1205 })
            {
                // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                Context.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(20, 100));
            }
            catch (Exception ex)
            {
                Context.ChangeTracker.Clear();
                // Disposal handles our own transaction. An external caller could otherwise
                // catch this exception and commit rows that failed verification.
                if (existing?.GetDbTransaction().Connection is not null)
                    await existing.RollbackAsync();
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
            }
        }
    }
}
