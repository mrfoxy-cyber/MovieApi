using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieAPI.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCreationTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Review",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Person",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "MovieMetadata",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "MovieDetails",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "MovieActor",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Languages",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Genre",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Currencies",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "BusinessRuleSettings",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Budget",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "Actor",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Review");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "MovieMetadata");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "MovieDetails");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "MovieActor");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Languages");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Genre");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Currencies");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "BusinessRuleSettings");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Budget");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Actor");
        }
    }
}
