using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations;

public partial class AddMoviePosterPath : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PosterPath", table: "MovieMetadata", type: "nvarchar(256)", maxLength: 256, nullable: true);

        // Only backfill existing demo releases once. Future reads use the stored path even after a rename.
        migrationBuilder.Sql("""
            UPDATE movie SET PosterPath = art.PosterPath
            FROM dbo.MovieMetadata AS movie
            JOIN (VALUES
                (N'Lost in Time', N'posters/lost-in-time.png'),
                (N'The Last Ferry', N'posters/the-last-ferry.png'),
                (N'Signals at Dawn', N'posters/signals-at-dawn.png'),
                (N'The Empty Platform', N'posters/the-empty-platform.png'),
                (N'Winter Letters', N'posters/winter-letters.png'),
                (N'The Glass Harbor', N'posters/the-glass-harbor.png'),
                (N'A Quiet Promise', N'posters/a-quiet-promise.png'),
                (N'The Blue Orchard', N'posters/the-blue-orchard.png'),
                (N'Before the Snow', N'posters/before-the-snow.png'),
                (N'The Paper Bridge', N'posters/the-paper-bridge.png'),
                (N'A Place to Return', N'posters/a-place-to-return.png'),
                (N'Unseen Summer', N'posters/unseen-summer.png'),
                (N'Orbit Nine', N'posters/orbit-nine.png'),
                (N'Echoes of Europa', N'posters/echoes-of-europa.png'),
                (N'The Silent Guest', N'posters/the-silent-guest.png'),
                (N'Wild Rivers', N'posters/wild-rivers.png'),
                (N'Beyond the Ice', N'posters/beyond-the-ice.png'),
                (N'Borderless Dreams', N'posters/borderless-dreams.png')
            ) AS art(Title, PosterPath)
            ON movie.Title = art.Title
            WHERE movie.PosterPath IS NULL;
            """);

        migrationBuilder.Sql(MovieView(", movie.PosterPath"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(MovieView(""));
        migrationBuilder.DropColumn(name: "PosterPath", table: "MovieMetadata");
    }

    private static string MovieView(string extraColumn) => $"""
        ALTER VIEW dbo.Movie AS
        SELECT movie.Id AS MovieId, movie.Title, movie.Year, movie.Duration, movie.Country,
               genre.Id AS GenreId, genre.Name AS GenreName,
               details.Id AS DetailsId, details.Synopsis,
               lang.Id AS LanguageId, lang.Name AS LanguageName,
               budget.Id AS BudgetId, budget.Amount AS BudgetAmount,
               currency.Id AS CurrencyId, currency.Name AS CurrencyName{extraColumn}
        FROM dbo.MovieMetadata AS movie
        JOIN dbo.Genre AS genre ON genre.Id = movie.GenreId
        LEFT JOIN dbo.MovieDetails AS details ON details.MovieId = movie.Id
        LEFT JOIN dbo.Languages AS lang ON lang.Id = details.LanguageId
        LEFT JOIN dbo.Budget AS budget ON budget.Id = details.BudgetId
        LEFT JOIN dbo.Currencies AS currency ON currency.Id = budget.CurrencyId
        """;
}
