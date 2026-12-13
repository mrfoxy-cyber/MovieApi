using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeparateMovieStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW [dbo].[vw_MovieDetails];");
            migrationBuilder.DropForeignKey(
                name: "FK_Movie_Genre_GenreId",
                table: "Movie");

            migrationBuilder.DropForeignKey(
                name: "FK_MovieActor_Movie_MovieId",
                table: "MovieActor");

            migrationBuilder.DropForeignKey(
                name: "FK_MovieDetails_Movie_MovieId",
                table: "MovieDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_Review_Movie_MovieId",
                table: "Review");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Movie",
                table: "Movie");

            migrationBuilder.RenameTable(
                name: "Movie",
                newName: "MovieMetadata");

            migrationBuilder.RenameIndex(
                name: "IX_Movie_GenreId",
                table: "MovieMetadata",
                newName: "IX_MovieMetadata_GenreId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_MovieMetadata",
                table: "MovieMetadata",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_MovieActor_MovieMetadata_MovieId",
                table: "MovieActor",
                column: "MovieId",
                principalTable: "MovieMetadata",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovieDetails_MovieMetadata_MovieId",
                table: "MovieDetails",
                column: "MovieId",
                principalTable: "MovieMetadata",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovieMetadata_Genre_GenreId",
                table: "MovieMetadata",
                column: "GenreId",
                principalTable: "Genre",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Review_MovieMetadata_MovieId",
                table: "Review",
                column: "MovieId",
                principalTable: "MovieMetadata",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.Sql("""
                EXEC(N'CREATE VIEW [dbo].[Movie] AS
                    SELECT movie.Id AS MovieId, movie.Title, movie.Year, movie.Duration,
                           genre.Id AS GenreId, genre.Name AS GenreName,
                           details.Id AS DetailsId, details.Synopsis,
                           lang.Id AS LanguageId, lang.Name AS LanguageName,
                           budget.Id AS BudgetId, budget.Amount AS BudgetAmount,
                           currency.Id AS CurrencyId, currency.Name AS CurrencyName
                    FROM dbo.MovieMetadata AS movie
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
            migrationBuilder.Sql("DROP VIEW [dbo].[Movie];");
            migrationBuilder.DropForeignKey(
                name: "FK_MovieActor_MovieMetadata_MovieId",
                table: "MovieActor");

            migrationBuilder.DropForeignKey(
                name: "FK_MovieDetails_MovieMetadata_MovieId",
                table: "MovieDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_MovieMetadata_Genre_GenreId",
                table: "MovieMetadata");

            migrationBuilder.DropForeignKey(
                name: "FK_Review_MovieMetadata_MovieId",
                table: "Review");

            migrationBuilder.DropPrimaryKey(
                name: "PK_MovieMetadata",
                table: "MovieMetadata");

            migrationBuilder.RenameTable(
                name: "MovieMetadata",
                newName: "Movie");

            migrationBuilder.RenameIndex(
                name: "IX_MovieMetadata_GenreId",
                table: "Movie",
                newName: "IX_Movie_GenreId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Movie",
                table: "Movie",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Movie_Genre_GenreId",
                table: "Movie",
                column: "GenreId",
                principalTable: "Genre",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MovieActor_Movie_MovieId",
                table: "MovieActor",
                column: "MovieId",
                principalTable: "Movie",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovieDetails_Movie_MovieId",
                table: "MovieDetails",
                column: "MovieId",
                principalTable: "Movie",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Review_Movie_MovieId",
                table: "Review",
                column: "MovieId",
                principalTable: "Movie",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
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
    }
}
