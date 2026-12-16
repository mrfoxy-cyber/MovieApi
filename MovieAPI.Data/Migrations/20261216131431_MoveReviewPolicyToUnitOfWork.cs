using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class MoveReviewPolicyToUnitOfWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutomaticReviewRefreshEnabled",
                table: "BusinessRuleSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "OlderMovieAgeThreshold",
                table: "BusinessRuleSettings",
                type: "int",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "ReviewRefreshIntervalMinutes",
                table: "BusinessRuleSettings",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BusinessRuleSettings_ReviewRefresh",
                table: "BusinessRuleSettings",
                sql: "[OlderMovieAgeThreshold] >= 0 AND [ReviewRefreshIntervalMinutes] > 0");

            migrationBuilder.Sql("""
                DROP TRIGGER dbo.TR_Review_ArchiveOldest, dbo.TR_MovieMetadata_ArchiveOldest,
                    dbo.TR_Review_LimitPerMovie, dbo.TR_BusinessRuleSettings_OlderReviews,
                    dbo.TR_BusinessRuleSettings_Validate;
                """);

            migrationBuilder.InstallScript("Sql.Procedures.ValidateSettingsExistence");
            migrationBuilder.InstallScript("Sql.Procedures.ValidateBudgetLimits");
            migrationBuilder.InstallScript("Sql.Procedures.RefreshActiveReviews");
            migrationBuilder.InstallScript("Sql.Triggers.TR_BusinessRuleSettings");
            migrationBuilder.InstallScript("Sql.Triggers.TR_Budget_BusinessLimits");

            // One-time backfill for existing movies, including gaps left by earlier deletions.
            // Subsequent refreshes use limits calculated by the unit of work.
            migrationBuilder.Sql("""
                DECLARE @limits nvarchar(max) = (
                    SELECT m.Id AS MovieId,
                        CASE WHEN m.[Year] < YEAR(SYSUTCDATETIME()) - 20
                             THEN s.MaxReviewsPerOlderMovie ELSE s.MaxReviewsPerMovie END AS ActiveLimit
                    FROM dbo.MovieMetadata m CROSS JOIN dbo.BusinessRuleSettings s
                    WHERE s.Id = 1 AND EXISTS (SELECT 1 FROM dbo.Review r WHERE r.MovieId = m.Id)
                    FOR JSON PATH
                );
                EXEC dbo.RefreshActiveReviews @Limits = @limits;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER dbo.TR_BusinessRuleSettings;");

            // Restore the committed trigger definitions without replaying column or index changes.
            var budget = new EnforceDocumentaryLimitsInServicesOnly().UpOperations
                .OfType<SqlOperation>().Single(op => op.Sql.StartsWith("ALTER TRIGGER dbo.TR_Budget_BusinessLimits"));
            migrationBuilder.Sql(budget.Sql);
            foreach (var trigger in new ArchiveOldestReviews().UpOperations.OfType<SqlOperation>())
                migrationBuilder.Sql(trigger.Sql.Replace("ALTER TRIGGER dbo.", "CREATE OR ALTER TRIGGER dbo."));

            migrationBuilder.Sql("""
                DROP PROCEDURE dbo.RefreshActiveReviews, dbo.ValidateBudgetLimits, dbo.ValidateSettingsExistence;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_BusinessRuleSettings_ReviewRefresh",
                table: "BusinessRuleSettings");

            migrationBuilder.DropColumn(
                name: "AutomaticReviewRefreshEnabled",
                table: "BusinessRuleSettings");

            migrationBuilder.DropColumn(
                name: "OlderMovieAgeThreshold",
                table: "BusinessRuleSettings");

            migrationBuilder.DropColumn(
                name: "ReviewRefreshIntervalMinutes",
                table: "BusinessRuleSettings");
        }
    }
}
