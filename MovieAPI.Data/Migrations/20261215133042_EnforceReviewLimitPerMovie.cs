using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnforceReviewLimitPerMovie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hold the table until the trigger is installed. Never discard existing reviews.
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT MovieId FROM dbo.Review WITH (TABLOCKX, HOLDLOCK)
                    GROUP BY MovieId
                    HAVING COUNT_BIG(*) > 10
                )
                    THROW 51003, 'BR-003: Resolve movies with more than 10 reviews before migrating.', 1;
                """);

            // BR-003 start
            // BR-003 notes: Check every destination movie in the statement. Hold key-range locks until commit so concurrent writers cannot both take the last place.
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review
                AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MovieId) RETURN;

                    IF EXISTS (
                        SELECT r.MovieId
                        FROM dbo.Review AS r WITH (UPDLOCK, HOLDLOCK)
                        WHERE r.MovieId IN (SELECT MovieId FROM inserted)
                        GROUP BY r.MovieId
                        HAVING COUNT_BIG(*) > 10
                    )
                        THROW 51003, 'BR-003: A movie can have at most 10 reviews.', 1;
                END;
                """);
            // BR-003 finish
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER dbo.TR_Review_LimitPerMovie;");
        }
    }
}
