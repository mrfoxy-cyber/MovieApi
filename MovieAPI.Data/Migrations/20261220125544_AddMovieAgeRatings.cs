using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMovieAgeRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DefaultMinimumAge",
                table: "MovieMetadata",
                type: "int",
                nullable: false,
                defaultValue: 18);

            migrationBuilder.CreateTable(
                name: "MovieAgeOverride",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MovieId = table.Column<int>(type: "int", nullable: false),
                    CountryCode = table.Column<string>(type: "varchar(2)", unicode: false, maxLength: 2, nullable: false),
                    MinimumAge = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovieAgeOverride", x => x.Id);
                    table.CheckConstraint("CK_MovieAgeOverride_CountryCode", "[CountryCode] COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'");
                    table.CheckConstraint("CK_MovieAgeOverride_MinimumAge", "[MinimumAge] BETWEEN 0 AND 99");
                    table.ForeignKey(
                        name: "FK_MovieAgeOverride_MovieMetadata_MovieId",
                        column: x => x.MovieId,
                        principalTable: "MovieMetadata",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovieMetadata_DefaultMinimumAge",
                table: "MovieMetadata",
                sql: "[DefaultMinimumAge] BETWEEN 0 AND 99");

            migrationBuilder.CreateIndex(
                name: "IX_MovieAgeOverride_MovieId_CountryCode",
                table: "MovieAgeOverride",
                columns: new[] { "MovieId", "CountryCode" },
                unique: true);

            migrationBuilder.Sql(MovieView(", movie.DefaultMinimumAge"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MovieView(""));
            migrationBuilder.DropTable(
                name: "MovieAgeOverride");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MovieMetadata_DefaultMinimumAge",
                table: "MovieMetadata");

            migrationBuilder.DropColumn(
                name: "DefaultMinimumAge",
                table: "MovieMetadata");
        }

        private static string MovieView(string age) => $"""
            ALTER VIEW dbo.Movie AS
            SELECT movie.Id AS MovieId, movie.Title, movie.Year, movie.Duration, movie.Country,
                   genre.Id AS GenreId, genre.Name AS GenreName,
                   details.Id AS DetailsId, details.Synopsis,
                   lang.Id AS LanguageId, lang.Name AS LanguageName,
                   budget.Id AS BudgetId, budget.Amount AS BudgetAmount,
                   currency.Id AS CurrencyId, currency.Name AS CurrencyName, movie.PosterPath{age}
            FROM dbo.MovieMetadata AS movie
            JOIN dbo.Genre AS genre ON genre.Id = movie.GenreId
            LEFT JOIN dbo.MovieDetails AS details ON details.MovieId = movie.Id
            LEFT JOIN dbo.Languages AS lang ON lang.Id = details.LanguageId
            LEFT JOIN dbo.Budget AS budget ON budget.Id = details.BudgetId
            LEFT JOIN dbo.Currencies AS currency ON currency.Id = budget.CurrencyId
            """;
    }
}
