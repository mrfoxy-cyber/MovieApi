using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUniqueMovieTitles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Refuse ambiguous or oversized data. Only the owner can decide how to rename it.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.MovieMetadata WITH (TABLOCKX, HOLDLOCK)
                           WHERE DATALENGTH(Title) > 900)
                    THROW 51001, 'BR-001: Shorten titles longer than 450 UTF-16 code units before migrating.', 1;
                IF EXISTS (SELECT 1 FROM dbo.MovieMetadata
                           GROUP BY Title COLLATE SQL_Latin1_General_CP1_CI_AS HAVING COUNT_BIG(*) > 1)
                    THROW 51001, 'BR-001: Resolve duplicate movie titles before migrating.', 1;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "MovieMetadata",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: false,
                collation: "SQL_Latin1_General_CP1_CI_AS",
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.Sql("EXEC sys.sp_refreshview N'dbo.Movie';");

            migrationBuilder.CreateIndex(
                name: "IX_MovieMetadata_Title",
                table: "MovieMetadata",
                column: "Title",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovieMetadata_Title_Trimmed",
                table: "MovieMetadata",
                sql: "DATALENGTH([Title]) = DATALENGTH(TRIM(NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)+NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)+NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)+NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288) FROM [Title]))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MovieMetadata_Title",
                table: "MovieMetadata");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MovieMetadata_Title_Trimmed",
                table: "MovieMetadata");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "MovieMetadata",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldMaxLength: 450,
                oldCollation: "SQL_Latin1_General_CP1_CI_AS");

            migrationBuilder.Sql("EXEC sys.sp_refreshview N'dbo.Movie';");
        }
    }
}
