using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMovieDetailsView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'CREATE VIEW [dbo].[vw_MovieDetails] AS
                    SELECT movie.Id AS MovieId, movie.Title, movie.Year, movie.Duration,
                           genre.Id AS GenreId, genre.Name AS GenreName,
                           details.Id AS DetailsId, details.Synopsis,
                           lang.Id AS LanguageId, lang.Name AS LanguageName,
                           budget.Id AS BudgetId, budget.Amount AS BudgetAmount,
                           currency.Id AS CurrencyId, currency.Name AS CurrencyName
                    FROM dbo.Movie AS movie
                    JOIN dbo.Genre AS genre ON genre.Id = movie.GenreId
                    LEFT JOIN dbo.MovieDetails AS details ON details.MovieId = movie.Id
                    LEFT JOIN dbo.Languages AS lang ON lang.Id = details.LanguageId
                    LEFT JOIN dbo.Budget AS budget ON budget.Id = details.BudgetId
                    LEFT JOIN dbo.Currencies AS currency ON currency.Id = budget.CurrencyId');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW [dbo].[vw_MovieDetails];");
        }
    }
}
