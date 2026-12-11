using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeMovieDetailsBudgetUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MovieDetails_BudgetId",
                table: "MovieDetails");

            // Keep the first use of each budget and give each additional movie its own copy.
            migrationBuilder.Sql("""
                DECLARE @copies TABLE (DetailsId int PRIMARY KEY, BudgetId int NOT NULL);

                WITH uses AS (
                    SELECT Id, BudgetId, ROW_NUMBER() OVER (PARTITION BY BudgetId ORDER BY Id) AS UseNumber
                    FROM dbo.MovieDetails
                )
                MERGE dbo.Budget AS target
                USING (
                    SELECT uses.Id AS DetailsId, budget.Amount, budget.CurrencyId
                    FROM uses
                    JOIN dbo.Budget AS budget ON budget.Id = uses.BudgetId
                    WHERE uses.UseNumber > 1
                ) AS source
                ON 1 = 0
                WHEN NOT MATCHED THEN
                    INSERT (Amount, CurrencyId) VALUES (source.Amount, source.CurrencyId)
                OUTPUT source.DetailsId, inserted.Id INTO @copies (DetailsId, BudgetId);

                UPDATE details SET BudgetId = copies.BudgetId
                FROM dbo.MovieDetails AS details
                JOIN @copies AS copies ON copies.DetailsId = details.Id;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_MovieDetails_BudgetId",
                table: "MovieDetails",
                column: "BudgetId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MovieDetails_BudgetId",
                table: "MovieDetails");

            migrationBuilder.CreateIndex(
                name: "IX_MovieDetails_BudgetId",
                table: "MovieDetails",
                column: "BudgetId");
        }
    }
}
