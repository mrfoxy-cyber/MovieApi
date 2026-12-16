using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class ArchiveOldestReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Review_MovieId",
                table: "Review");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAtUtc",
                table: "Review",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Review_MovieId_ArchivedAtUtc_CreatedAtUtc_Id",
                table: "Review",
                columns: new[] { "MovieId", "ArchivedAtUtc", "CreatedAtUtc", "Id" });

            ConfigureLimits(migrationBuilder, activeOnly: true);
            CreateArchiveTrigger(migrationBuilder, "TR_Review_ArchiveOldest", "Review AFTER INSERT",
                "SELECT DISTINCT MovieId FROM inserted WHERE ArchivedAtUtc IS NULL");
            CreateArchiveTrigger(migrationBuilder, "TR_MovieMetadata_ArchiveOldest", "MovieMetadata AFTER UPDATE",
                "SELECT i.Id AS MovieId FROM inserted i JOIN deleted d ON d.Id = i.Id WHERE i.[Year] <> d.[Year]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER dbo.TR_Review_ArchiveOldest, dbo.TR_MovieMetadata_ArchiveOldest;");
            ConfigureLimits(migrationBuilder, activeOnly: false);

            migrationBuilder.DropIndex(
                name: "IX_Review_MovieId_ArchivedAtUtc_CreatedAtUtc_Id",
                table: "Review");

            migrationBuilder.DropColumn(
                name: "ArchivedAtUtc",
                table: "Review");

            migrationBuilder.CreateIndex(
                name: "IX_Review_MovieId",
                table: "Review",
                column: "MovieId");
        }

        // BR-003 start
        // The same ranking handles multi-row inserts and release-year corrections.
        // SQL Server sorts unknown creation times last in descending order.
        private static void CreateArchiveTrigger(MigrationBuilder migrationBuilder, string name, string target,
            string affectedMovies)
        {
            migrationBuilder.Sql($"""
                CREATE TRIGGER dbo.{name} ON dbo.{target}
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT EXISTS ({affectedMovies}) RETURN;
                    DECLARE @general int, @older int, @now datetimeoffset = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
                    SELECT @general = MaxReviewsPerMovie, @older = MaxReviewsPerOlderMovie
                    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @general IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;

                    ;WITH Affected AS ({affectedMovies}),
                    Ranked AS (
                        SELECT r.Id,
                               ROW_NUMBER() OVER (PARTITION BY r.MovieId ORDER BY r.CreatedAtUtc DESC, r.Id DESC) AS Position,
                               CASE WHEN m.[Year] < YEAR(@now) - 20 AND @older < @general
                                    THEN @older ELSE @general END AS ActiveLimit
                        FROM Affected a
                        JOIN dbo.MovieMetadata m WITH (UPDLOCK, HOLDLOCK) ON m.Id = a.MovieId
                        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = a.MovieId
                        WHERE r.ArchivedAtUtc IS NULL
                    )
                    UPDATE r SET ArchivedAtUtc = @now
                    FROM dbo.Review r JOIN Ranked ranked ON ranked.Id = r.Id
                    WHERE ranked.Position > ranked.ActiveLimit;
                END;
                """);
        }

        // Moving or reactivating a review cannot displace another review.
        private static void ConfigureLimits(MigrationBuilder migrationBuilder, bool activeOnly)
        {
            var changed = activeOnly ? "UPDATE(MovieId) OR UPDATE(ArchivedAtUtc)" : "UPDATE(MovieId)";
            var events = activeOnly ? "UPDATE" : "INSERT, UPDATE";
            var active = activeOnly ? "WHERE ArchivedAtUtc IS NULL" : "";
            var joinActive = activeOnly ? "AND r.ArchivedAtUtc IS NULL" : "";
            migrationBuilder.Sql($"""
                ALTER TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review AFTER {events}
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT ({changed}) RETURN;
                    IF NOT EXISTS (SELECT 1 FROM inserted {active}) RETURN;
                    DECLARE @general int, @older int;
                    SELECT @general = MaxReviewsPerMovie, @older = MaxReviewsPerOlderMovie
                    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @general IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;

                    IF EXISTS (
                        SELECT m.Id FROM dbo.MovieMetadata m WITH (HOLDLOCK)
                        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = m.Id {joinActive}
                        WHERE m.Id IN (SELECT MovieId FROM inserted {active})
                        GROUP BY m.Id, m.[Year]
                        HAVING COUNT_BIG(*) > @general
                            OR (m.[Year] < YEAR(SYSUTCDATETIME()) - 20 AND COUNT_BIG(*) > @older)
                    )
                        THROW 51003, 'BR-003: Movie review limit exceeded.', 1;
                END;
                """);

            migrationBuilder.Sql($"""
                ALTER TRIGGER dbo.TR_BusinessRuleSettings_OlderReviews
                ON dbo.BusinessRuleSettings AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MaxReviewsPerOlderMovie) RETURN;
                    DECLARE @older int = (SELECT MaxReviewsPerOlderMovie FROM inserted);
                    IF @older >= (SELECT MaxReviewsPerOlderMovie FROM deleted) RETURN;
                    IF EXISTS (
                        SELECT m.Id FROM dbo.MovieMetadata m WITH (HOLDLOCK)
                        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = m.Id {joinActive}
                        WHERE m.[Year] < YEAR(SYSUTCDATETIME()) - 20
                        GROUP BY m.Id HAVING COUNT_BIG(*) > @older
                    )
                        THROW 51003, 'BR-003: Older movies exceed the proposed review limit.', 1;
                END;
                """);

            migrationBuilder.Sql($"""
                ALTER TRIGGER dbo.TR_BusinessRuleSettings_Validate
                ON dbo.BusinessRuleSettings AFTER INSERT, UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    DECLARE @reviews int, @minimum decimal(18,4);
                    SELECT @reviews = MaxReviewsPerMovie, @minimum = MinMovieBudget
                    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @reviews IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;
                    IF EXISTS (
                        SELECT MovieId FROM dbo.Review WITH (UPDLOCK, HOLDLOCK) {active}
                        GROUP BY MovieId HAVING COUNT_BIG(*) > @reviews
                    )
                        THROW 51003, 'BR-003: Movie review limit exceeded.', 1;
                    IF EXISTS (SELECT 1 FROM dbo.Budget WITH (HOLDLOCK) WHERE Amount < @minimum)
                        THROW 51008, 'BR-008: Budget below the configured minimum.', 1;
                END;
                """);
        }
        // BR-003 finish
    }
}
