using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MovieAPI.Data.Transactions;

/// <summary>Manage serializable SQL Server transactions for a single EF Core context.</summary>
public abstract class TransactionalUnitOfWork<TContext>(TContext context) where TContext : DbContext
{
    // A rejected service result can occur before any save in a caller-owned transaction.
    private long _flushCount;

    protected TContext Context { get; } = context;

    protected abstract void OnTransactionReset();
    protected abstract Exception? MapTransactionError(Exception error);

    /// <summary>Write pending rows while retaining original values for checks before commit.</summary>
    protected async Task<int> FlushAsync()
    {
        var database = Context.Database;
        var previous = database.AutoSavepointsEnabled;
        database.AutoSavepointsEnabled = false;
        try
        {
            var saved = await Context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            _flushCount++;
            return saved;
        }
        finally { database.AutoSavepointsEnabled = previous; }
    }

    /// <summary>Stage work on a fresh context while sharing an existing transaction.</summary>
    protected async Task<T> RunIsolatedWriteAsync<T>(
        Func<TContext> createScope, Func<TContext, Task<T>> action)
    {
        await using var scope = createScope();
        var transaction = Context.Database.CurrentTransaction;
        if (transaction is not null)
        {
            scope.Database.SetDbConnection(Context.Database.GetDbConnection());
            await scope.Database.UseTransactionAsync(transaction.GetDbTransaction());
        }

        try { return await action(scope); }
        finally
        {
            OnTransactionReset();
            // A rollback on the separate tracker also ends the caller's SQL transaction.
            if (transaction is not null && transaction.GetDbTransaction().Connection is null)
                await Context.Database.UseTransactionAsync(null);
        }
    }

    /// <summary>A failed save or verification rolls back the entire transaction, including earlier saves. A rejection before saving only discards the pending edits.</summary>
    protected async Task<T> RunWriteAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        if (Context.Database.CurrentTransaction is not { } transaction)
            return await RunInTransactionAsync(action, maxDeadlockRetries, accept);

        // A review edit and its archive updates must succeed together. Consider a savepoint
        // here only if a batch needs to keep earlier saves when this operation fails.
        var before = _flushCount;
        T result;
        try
        {
            result = await action();
        }
        catch
        {
            Context.ChangeTracker.Clear();
            await RollbackAsync();
            throw;
        }

        if (accept is not null && !accept(result))
        {
            Context.ChangeTracker.Clear();
            if (_flushCount != before)
                await RollbackAsync();
        }
        return result;

        async Task RollbackAsync()
        {
            OnTransactionReset();
            // An inner save or SQL Server may already have ended the transaction.
            if (transaction.GetDbTransaction().Connection is not null)
                await transaction.RollbackAsync();
        }
    }

    /// <summary>Nested writes join the existing transaction. A standalone save starts its own serializable transaction.</summary>
    /// <remarks>On SQL Server error 1205 the transaction owner can replay the full operation up to the configured retry limit. It clears tracked changes after each failure. A standalone save cannot reconstruct the caller’s earlier work, so it does not retry. Keep external side effects outside a retried operation.</remarks>
    protected async Task<T> RunInTransactionAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null)
    {
        if (Context.Database.CurrentTransaction is not null)
            return await action();

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // Keep the rows and ranges read by the operation stable until commit.
                await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var result = await action();

                if (accept is not null && !accept(result))
                {
                    Context.ChangeTracker.Clear();
                    await transaction.RollbackAsync();
                }
                else
                    await transaction.CommitAsync();
                return result;
            }
            catch (Exception ex) when (attempt < maxDeadlockRetries &&
                ex.GetBaseException() is SqlException { Number: 1205 })
            {
                // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                Context.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(20, 100));
            }
            catch (Exception ex)
            {
                Context.ChangeTracker.Clear();
                if (MapTransactionError(ex) is { } mapped)
                    throw mapped;
                throw;
            }
            finally
            {
                // This attempt has committed or rolled back, including before a deadlock retry.
                OnTransactionReset();
            }
        }
    }
}
