using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureBusinessRuleLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BusinessRuleSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    MaxReviewsPerMovie = table.Column<int>(type: "int", nullable: false),
                    MaxActorsPerDocumentary = table.Column<int>(type: "int", nullable: false),
                    MaxDocumentaryBudget = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    MinMovieBudget = table.Column<decimal>(type: "decimal(18,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessRuleSettings", x => x.Id);
                    table.CheckConstraint("CK_BusinessRuleSettings_Budgets", "[MinMovieBudget] >= 0 AND [MaxDocumentaryBudget] >= [MinMovieBudget]");
                    table.CheckConstraint("CK_BusinessRuleSettings_Counts", "[MaxReviewsPerMovie] > 0 AND [MaxActorsPerDocumentary] > 0");
                    table.CheckConstraint("CK_BusinessRuleSettings_SingleRow", "[Id] = 1");
                });

            CreateLimitTriggers(migrationBuilder);

            // Seeding also validates pre-existing data. A violation aborts the migration.
            migrationBuilder.Sql("""
                INSERT dbo.BusinessRuleSettings
                    (Id, MaxReviewsPerMovie, MaxActorsPerDocumentary, MaxDocumentaryBudget, MinMovieBudget)
                VALUES (1, 10, 10, 1000000, 0);
                """);
        }

        // Also used when rolling back EnforceDocumentaryLimitsInServicesOnly.
        internal static void CreateLimitTriggers(MigrationBuilder migrationBuilder)
        {
            // Reuse the same checks for a settings change (all rows) and for each write
            // (only affected rows). All filters below are fixed migration SQL.
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_BusinessRuleSettings_Validate
                ON dbo.BusinessRuleSettings AFTER INSERT, UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                """ + ReadSettings + Reviews() + Cast() + MaximumBudget() + MinimumBudget() + "END;");

            migrationBuilder.Sql("""
                ALTER TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MovieId) RETURN;
                """ + ReadSettings + Reviews("r.MovieId IN (SELECT MovieId FROM inserted)") + "END;");

            AddTrigger("MovieActor", "INSERT, UPDATE", "UPDATE(MovieId)",
                Cast("m.Id IN (SELECT MovieId FROM inserted)"));
            AddTrigger("MovieMetadata", "UPDATE", "UPDATE(GenreId)",
                Cast("m.Id IN (SELECT Id FROM inserted)") +
                MaximumBudget("m.MovieId IN (SELECT Id FROM inserted)"));
            AddTrigger("Genre", "UPDATE", "UPDATE(Name)",
                Cast("m.GenreId IN (SELECT Id FROM inserted)") +
                MaximumBudget("m.GenreId IN (SELECT Id FROM inserted)"));
            AddTrigger("MovieDetails", "INSERT, UPDATE", "UPDATE(MovieId) OR UPDATE(BudgetId)",
                MaximumBudget("m.DetailsId IN (SELECT Id FROM inserted)"));
            AddTrigger("Budget", "INSERT, UPDATE", "UPDATE(Amount) OR UPDATE(CurrencyId)",
                MinimumBudget("b.Id IN (SELECT Id FROM inserted)") +
                MaximumBudget("m.BudgetId IN (SELECT Id FROM inserted)"));
            AddTrigger("Currencies", "UPDATE", "UPDATE(Name)",
                MaximumBudget("m.CurrencyId IN (SELECT Id FROM inserted)"));

            void AddTrigger(string table, string events, string changed, string checks) =>
                migrationBuilder.Sql($"""
                    CREATE TRIGGER dbo.TR_{table}_BusinessLimits
                    ON dbo.{table} AFTER {events}
                    AS
                    BEGIN
                        SET NOCOUNT ON;
                        IF NOT ({changed}) RETURN;
                        {ReadSettings}
                        {checks}
                    END;
                    """);
        }

        // HOLDLOCK keeps the settings row and the checked data stable until commit.
        private const string ReadSettings = """

            DECLARE @reviews int, @actors int, @maximum decimal(18,4), @minimum decimal(18,4);
            SELECT @reviews = MaxReviewsPerMovie, @actors = MaxActorsPerDocumentary,
                   @maximum = MaxDocumentaryBudget, @minimum = MinMovieBudget
            FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
            IF @reviews IS NULL
                THROW 51000, 'Business rule settings are required.', 1;

            """;

        // BR-003 start
        private static string Reviews(string filter = "1 = 1") => $"""
            IF EXISTS (
                SELECT r.MovieId FROM dbo.Review r WITH (UPDLOCK, HOLDLOCK)
                WHERE {filter}
                GROUP BY r.MovieId HAVING COUNT_BIG(*) > @reviews
            )
                THROW 51003, 'BR-003: Movie review limit exceeded.', 1;

            """;
        // BR-003 finish

        // BR-005 start
        private static string Cast(string filter = "1 = 1") => $"""
            IF EXISTS (
                SELECT m.Id FROM dbo.MovieMetadata m WITH (HOLDLOCK)
                JOIN dbo.Genre g WITH (HOLDLOCK) ON g.Id = m.GenreId
                JOIN dbo.MovieActor a WITH (UPDLOCK, HOLDLOCK) ON a.MovieId = m.Id
                WHERE UPPER(g.Name) = 'DOCUMENTARY' AND {filter}
                GROUP BY m.Id HAVING COUNT_BIG(*) > @actors
            )
                THROW 51005, 'BR-005: Documentary cast limit exceeded.', 1;

            """;
        // BR-005 finish

        // BR-006 start
        private static string MaximumBudget(string filter = "1 = 1") => $"""
            IF EXISTS (
                SELECT 1 FROM dbo.Movie m WITH (HOLDLOCK)
                WHERE UPPER(m.GenreName) = 'DOCUMENTARY'
                  AND UPPER(m.CurrencyName) IN ('SEK', 'USD', 'EUR')
                  AND m.BudgetAmount > @maximum AND {filter}
            )
                THROW 51006, 'BR-006: Documentary budget limit exceeded.', 1;

            """;
        // BR-006 finish

        // BR-008 start
        private static string MinimumBudget(string filter = "1 = 1") => $"""
            IF EXISTS (
                SELECT 1 FROM dbo.Budget b WITH (HOLDLOCK)
                WHERE b.Amount < @minimum AND {filter}
            )
                THROW 51008, 'BR-008: Budget below the configured minimum.', 1;

            """;
        // BR-008 finish

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT MovieId FROM dbo.Review WITH (TABLOCKX, HOLDLOCK)
                    GROUP BY MovieId HAVING COUNT_BIG(*) > 10
                )
                    THROW 51003, 'Resolve movies with more than 10 reviews before rolling back.', 1;

                DROP TRIGGER dbo.TR_MovieActor_BusinessLimits, dbo.TR_MovieMetadata_BusinessLimits,
                    dbo.TR_Genre_BusinessLimits, dbo.TR_MovieDetails_BusinessLimits,
                    dbo.TR_Budget_BusinessLimits, dbo.TR_Currencies_BusinessLimits;
                """);

            migrationBuilder.Sql("""
                ALTER TRIGGER dbo.TR_Review_LimitPerMovie
                ON dbo.Review AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(MovieId) RETURN;
                    IF EXISTS (
                        SELECT r.MovieId FROM dbo.Review r WITH (UPDLOCK, HOLDLOCK)
                        WHERE r.MovieId IN (SELECT MovieId FROM inserted)
                        GROUP BY r.MovieId HAVING COUNT_BIG(*) > 10
                    )
                        THROW 51003, 'BR-003: A movie can have at most 10 reviews.', 1;
                END;
                """);

            migrationBuilder.DropTable(
                name: "BusinessRuleSettings");
        }
    }
}
