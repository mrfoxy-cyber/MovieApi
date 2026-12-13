using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddActorView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIEW [dbo].[vw_Actor] AS
                SELECT actor.[Id], actor.[StageName], person.[Name], person.[LastName],
                    NULLIF(person.[BirthDate], CONVERT(datetime2, '0001-01-01T00:00:00')) AS [BirthDate]
                FROM [dbo].[Actor] AS actor
                INNER JOIN [dbo].[Person] AS person ON person.[Id] = actor.[PersonId];
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW [dbo].[vw_Actor];");
        }
    }
}
