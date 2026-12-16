using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakePersonBirthDateNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "BirthDate",
                table: "Person",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            // Before this migration, the API reserved DateTime.MinValue for unknown dates.
            migrationBuilder.Sql("""
                UPDATE [dbo].[Person] SET [BirthDate] = NULL
                WHERE [BirthDate] = CONVERT(datetime2, '0001-01-01T00:00:00');
                """);

            migrationBuilder.Sql("""
                ALTER VIEW [dbo].[vw_Actor] AS
                SELECT actor.[Id], actor.[StageName], person.[Name], person.[LastName], person.[BirthDate]
                FROM [dbo].[Actor] AS actor
                INNER JOIN [dbo].[Person] AS person ON person.[Id] = actor.[PersonId];
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE [dbo].[Person] SET [BirthDate] = CONVERT(datetime2, '0001-01-01T00:00:00')
                WHERE [BirthDate] IS NULL;
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "BirthDate",
                table: "Person",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.Sql("""
                ALTER VIEW [dbo].[vw_Actor] AS
                SELECT actor.[Id], actor.[StageName], person.[Name], person.[LastName],
                    NULLIF(person.[BirthDate], CONVERT(datetime2, '0001-01-01T00:00:00')) AS [BirthDate]
                FROM [dbo].[Actor] AS actor
                INNER JOIN [dbo].[Person] AS person ON person.[Id] = actor.[PersonId];
                """);
        }
    }
}
