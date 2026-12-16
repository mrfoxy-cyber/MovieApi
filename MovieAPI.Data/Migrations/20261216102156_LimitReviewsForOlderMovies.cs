using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class LimitReviewsForOlderMovies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BusinessRuleSettings_Counts",
                table: "BusinessRuleSettings");

            migrationBuilder.AddColumn<int>(
                name: "MaxReviewsPerOlderMovie",
                table: "BusinessRuleSettings",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BusinessRuleSettings_Counts",
                table: "BusinessRuleSettings",
                sql: "[MaxReviewsPerMovie] > 0 AND [MaxReviewsPerOlderMovie] > 0 AND [MaxActorsPerDocumentary] > 0");

            // BR-003 start
            // Leave existing reviews intact, including movies that have aged past the threshold.
            migrationBuilder.Sql("""
                ALTER TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MovieId) RETURN;
                    DECLARE @general int, @older int;
                    SELECT @general = MaxReviewsPerMovie, @older = MaxReviewsPerOlderMovie
                    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @general IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;

                    IF EXISTS (
                        SELECT m.Id
                        FROM dbo.MovieMetadata m WITH (HOLDLOCK)
                        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = m.Id
                        WHERE m.Id IN (SELECT MovieId FROM inserted)
                        GROUP BY m.Id, m.[Year]
                        HAVING COUNT_BIG(*) > @general
                            OR (m.[Year] < YEAR(SYSUTCDATETIME()) - 20 AND COUNT_BIG(*) > @older)
                    )
                        THROW 51003, 'BR-003: Movie review limit exceeded.', 1;
                END;
                """);

            // Allow unrelated settings changes even if a movie has aged into the lower limit.
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_BusinessRuleSettings_OlderReviews
                ON dbo.BusinessRuleSettings AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MaxReviewsPerOlderMovie) RETURN;
                    DECLARE @older int = (SELECT MaxReviewsPerOlderMovie FROM inserted);
                    IF @older >= (SELECT MaxReviewsPerOlderMovie FROM deleted) RETURN;
                    IF EXISTS (
                        SELECT m.Id FROM dbo.MovieMetadata m WITH (HOLDLOCK)
                        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = m.Id
                        WHERE m.[Year] < YEAR(SYSUTCDATETIME()) - 20
                        GROUP BY m.Id HAVING COUNT_BIG(*) > @older
                    )
                        THROW 51003, 'BR-003: Older movies exceed the proposed review limit.', 1;
                END;
                """);
            // BR-003 finish
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER dbo.TR_BusinessRuleSettings_OlderReviews;");
            migrationBuilder.Sql("""
                ALTER TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MovieId) RETURN;
                    DECLARE @reviews int;
                    SELECT @reviews = MaxReviewsPerMovie FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @reviews IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;
                    IF EXISTS (
                        SELECT MovieId FROM dbo.Review WITH (UPDLOCK, HOLDLOCK)
                        WHERE MovieId IN (SELECT MovieId FROM inserted)
                        GROUP BY MovieId HAVING COUNT_BIG(*) > @reviews
                    )
                        THROW 51003, 'BR-003: Movie review limit exceeded.', 1;
                END;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_BusinessRuleSettings_Counts",
                table: "BusinessRuleSettings");

            migrationBuilder.DropColumn(
                name: "MaxReviewsPerOlderMovie",
                table: "BusinessRuleSettings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BusinessRuleSettings_Counts",
                table: "BusinessRuleSettings",
                sql: "[MaxReviewsPerMovie] > 0 AND [MaxActorsPerDocumentary] > 0");
        }
    }
}
