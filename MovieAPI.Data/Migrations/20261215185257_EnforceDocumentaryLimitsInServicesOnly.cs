using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnforceDocumentaryLimitsInServicesOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER dbo.TR_MovieActor_BusinessLimits, dbo.TR_MovieMetadata_BusinessLimits,
                    dbo.TR_Genre_BusinessLimits, dbo.TR_MovieDetails_BusinessLimits,
                    dbo.TR_Currencies_BusinessLimits;
                """);

            // Only the review limit and the budget floor constrain existing data.
            migrationBuilder.Sql("""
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
                        SELECT MovieId FROM dbo.Review WITH (UPDLOCK, HOLDLOCK)
                        GROUP BY MovieId HAVING COUNT_BIG(*) > @reviews
                    )
                        THROW 51003, 'BR-003: Movie review limit exceeded.', 1;

                    IF EXISTS (SELECT 1 FROM dbo.Budget WITH (HOLDLOCK) WHERE Amount < @minimum)
                        THROW 51008, 'BR-008: Budget below the configured minimum.', 1;
                END;
                """);

            // BR-008 start
            migrationBuilder.Sql("""
                ALTER TRIGGER dbo.TR_Budget_BusinessLimits
                ON dbo.Budget AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(Amount) RETURN;
                    DECLARE @minimum decimal(18,4);
                    SELECT @minimum = MinMovieBudget
                    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
                    IF @minimum IS NULL
                        THROW 51000, 'Business rule settings are required.', 1;
                    IF EXISTS (SELECT 1 FROM inserted WHERE Amount < @minimum)
                        THROW 51008, 'BR-008: Budget below the configured minimum.', 1;
                END;
                """);
            // BR-008 finish
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER dbo.TR_BusinessRuleSettings_Validate, dbo.TR_Budget_BusinessLimits;
                """);
            ConfigureBusinessRuleLimits.CreateLimitTriggers(migrationBuilder);

            // Validate current data against the restored rules before committing the rollback.
            migrationBuilder.Sql("UPDATE dbo.BusinessRuleSettings SET Id = Id WHERE Id = 1;");
        }
    }
}
