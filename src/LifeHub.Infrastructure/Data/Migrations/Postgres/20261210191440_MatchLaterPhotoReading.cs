using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class MatchLaterPhotoReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReadAt",
                table: "mv_match_queue",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReadAttempts",
                table: "mv_match_queue",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ReadSummary",
                table: "mv_match_queue",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecondPhotoPath",
                table: "mv_match_queue",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Suggestions",
                table: "mv_match_queue",
                type: "character varying(8000)",
                maxLength: 8000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReadAt",
                table: "mv_match_queue");

            migrationBuilder.DropColumn(
                name: "ReadAttempts",
                table: "mv_match_queue");

            migrationBuilder.DropColumn(
                name: "ReadSummary",
                table: "mv_match_queue");

            migrationBuilder.DropColumn(
                name: "SecondPhotoPath",
                table: "mv_match_queue");

            migrationBuilder.DropColumn(
                name: "Suggestions",
                table: "mv_match_queue");
        }
    }
}
