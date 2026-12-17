using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MovieAPI.Data.Transactions;

/// <summary>Manage serializable SQL Server transactions for a single EF Core context.</summary>
public abstract class TransactionalUnitOfWork<TContext>(TContext context) where TContext : DbContext
{
    private long _saveVersion;

    protected TContext Context { get; } = context;

    protected abstract void OnTransactionReset();
    protected abstract Exception? MapTransactionError(Exception error);

    /// <summary>Write pending rows while retaining original values for checks before commit.</summary>
    protected async Task<int> FlushAsync()
    {
        var saved = await Context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
        _saveVersion++;
        return saved;
    }

    /// <summary>Stage work on a fresh context while sharing an existing transaction.</summary>
    protected async Task<T> RunIsolatedWriteAsync<T>(
        Func<TContext> createScope, Func<TContext, Task<T>> action)
    {
        await using var scope = createScope();
        if (Context.Database.CurrentTransaction is { } transaction)
        {
            scope.Database.SetDbConnection(Context.Database.GetDbConnection());
            await scope.Database.UseTransactionAsync(transaction.GetDbTransaction());
        }

        try { return await action(scope); }
        finally { OnTransactionReset(); }
    }

    /// <summary>Nested writes use a savepoint. Only a transaction owner can replay an operation.</summary>
    protected Task<T> RunWriteAsync<T>(Func<Task<T>> action, int maxDeadlockRetries,
        Func<T, bool>? accept = null) =>
        Context.Database.CurrentTransaction is { } transaction
            ? WithSavepointAsync(transaction, action, accept)
            : RunInTransactionAsync(action, maxDeadlockRetries, accept);

    /// <summary>Protect earlier saves when joined writes fail. Without savepoints SQL Server must roll back the transaction.</summary>
    private async Task<T> WithSavepointAsync<T>(IDbContextTransaction transaction, Func<Task<T>> action,
        Func<T, bool>? accept = null)
    {
        var before = _saveVersion;
        var savepoint = Guid.NewGuid().ToString("N");
        if (transaction.SupportsSavepoints)
            await transaction.CreateSavepointAsync(savepoint);

        T result;
        try
        {
            result = await action();
        }
        catch
        {
            await RollbackAsync();
            throw;
        }

        if (accept is not null && !accept(result))
        {
            // A normal rejection before saving has no SQL writes to undo. In particular,
            // preserve the caller's earlier saves when MARS disables savepoints.
            if (!transaction.SupportsSavepoints && _saveVersion == before)
                Context.ChangeTracker.Clear();
            else
                await RollbackAsync();
        }
        return result;

        async Task RollbackAsync()
        {
            Context.ChangeTracker.Clear();
            OnTransactionReset();
            // SQL Server may already have rolled back a deadlock victim.
            if (transaction.GetDbTransaction().Connection is not null)
            {
                if (transaction.SupportsSavepoints)
                    await transaction.RollbackToSavepointAsync(savepoint);
                else
                    await transaction.RollbackAsync();
            }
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
