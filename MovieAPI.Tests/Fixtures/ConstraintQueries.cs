using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Data;

namespace MovieAPI.Tests.Fixtures;

// Send writes directly to SQL Server to exercise the database constraints.
internal static class ConstraintQueries
{
    public static Task InsertMovieAsync(this MovieContext db, int genreId, string title) =>
        ExecuteAsync(db, "InsertMovie.sql", new SqlParameter("@GenreId", genreId),
            new SqlParameter("@Title", title));

    public static Task RenameMovieAsync(this MovieContext db, int movieId, string title) =>
        ExecuteAsync(db, "RenameMovie.sql", new SqlParameter("@MovieId", movieId),
            new SqlParameter("@Title", title));

    public static Task InsertCastMemberAsync(this MovieContext db, int movieId, int actorId) =>
        ExecuteAsync(db, "InsertCastMember.sql", new SqlParameter("@MovieId", movieId),
            new SqlParameter("@ActorId", actorId));

    public static Task MoveDetailsAsync(this MovieContext db, int detailsId, int movieId) =>
        ExecuteAsync(db, "MoveDetails.sql", new SqlParameter("@DetailsId", detailsId),
            new SqlParameter("@MovieId", movieId));

    public static Task AssignBudgetAsync(this MovieContext db, int detailsId, int budgetId) =>
        ExecuteAsync(db, "AssignBudget.sql", new SqlParameter("@DetailsId", detailsId),
            new SqlParameter("@BudgetId", budgetId));

    public static Task<int> UpdateBudgetAmountAsync(this MovieContext db, int budgetId, decimal amount) =>
        ExecuteAsync(db, "UpdateBudgetAmount.sql", new SqlParameter("@BudgetId", budgetId),
            new SqlParameter("@Amount", amount));

    public static Task DeleteActorAsync(this MovieContext db, int actorId) =>
        ExecuteAsync(db, "DeleteActor.sql", new SqlParameter("@ActorId", actorId));

    public static Task DeleteGenreAsync(this MovieContext db, int genreId) =>
        ExecuteAsync(db, "DeleteGenre.sql", new SqlParameter("@GenreId", genreId));

    private static Task<int> ExecuteAsync(MovieContext db, string file, params SqlParameter[] parameters)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sql", "Constraints", file);
        return db.Database.ExecuteSqlRawAsync(File.ReadAllText(path), parameters);
    }
}
