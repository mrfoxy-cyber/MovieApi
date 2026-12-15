using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.Models;
using MovieAPI.Core.Errors;

namespace MovieAPI.Data.Repositories
{
    public class UnitOfWork : IUnitOfwork
    {
        private readonly MovieContext _context;

        public IMovieRepository Movies { get; }
        public IActorRepository Actors { get; }
        public IReviewRepository Reviews { get; }
        public IGenreRepository Genres { get; }
        public IPersonRepository Persons { get; }
        public IReportRepository Reports { get; }

        public UnitOfWork(MovieContext context)
        {
            _context = context;

            Movies = new MovieRepository(context);
            Actors = new ActorRepository(context);
            Reviews = new ReviewRepository(context);
            Genres = new GenreRepository(context);
            Persons = new PersonRepository(context);
            Reports = new ReportRepository(context);
        }

        // Read a fresh row inside each serializable transaction, including deadlock retries.
        public Task<BusinessRuleSettings> GetBusinessRuleSettingsAsync() =>
            _context.Set<BusinessRuleSettings>().AsNoTracking().SingleAsync(s => s.Id == 1);

        public bool HasPendingChanges() => _context.ChangeTracker.HasChanges();

        public async Task<int> SaveChangesAsync()
        {
            return await _context.SaveChangesAsync();
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action)
        {
            if (_context.Database.CurrentTransaction is not null)
                return await action();

            const int maxDeadlockRetries = 2;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    // Keep the rows and ranges checked by a business rule stable until commit.
                    await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                    var result = await action();

                    await transaction.CommitAsync();
                    return result;
                }
                catch (Exception ex) when (attempt < maxDeadlockRetries &&
                    ex.GetBaseException() is SqlException { Number: 1205 })
                {
                    // SQL Server rolled back the deadlock victim. Repeat all reads and writes.
                    _context.ChangeTracker.Clear();
                    await Task.Delay(Random.Shared.Next(20, 100));
                }
                catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: 2601 } duplicate &&
                    duplicate.Message.Contains("'IX_MovieMetadata_Title'", StringComparison.Ordinal))
                {
                    _context.ChangeTracker.Clear();
                    throw new BusinessRuleConflictException(ErrorMessages.MovieTitleInUse, ex, nameof(MovieMetadata.Title));
                }
                catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: 51003 or 51008 } sql)
                {
                    _context.ChangeTracker.Clear();
                    throw new BusinessRuleConflictException(sql.Number switch
                    {
                        51003 => "The movie has reached its review limit.",
                        _ => "The budget would fall below the minimum."
                    }, ex);
                }
                catch
                {
                    _context.ChangeTracker.Clear();
                    throw;
                }
            }
        }
    }
}
