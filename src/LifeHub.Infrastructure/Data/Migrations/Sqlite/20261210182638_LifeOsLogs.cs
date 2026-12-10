using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class LifeOsLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lo_connections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Context = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    EveryDays = table.Column<int>(type: "INTEGER", nullable: true),
                    LastContact = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_connections", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_decisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Why = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Expected = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    ReviewOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Verdict = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_decisions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_study_cards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Deck = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Front = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    Back = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    Box = table.Column<int>(type: "INTEGER", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Reviews = table.Column<int>(type: "INTEGER", nullable: false),
                    Lapses = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_study_cards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_work_wins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Impact = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    Tag = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_work_wins", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lo_decisions_ReviewOn",
                table: "lo_decisions",
                column: "ReviewOn");

            migrationBuilder.CreateIndex(
                name: "IX_lo_study_cards_Deck_DueOn",
                table: "lo_study_cards",
                columns: new[] { "Deck", "DueOn" });

            migrationBuilder.CreateIndex(
                name: "IX_lo_work_wins_Date",
                table: "lo_work_wins",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lo_connections");

            migrationBuilder.DropTable(
                name: "lo_decisions");

            migrationBuilder.DropTable(
                name: "lo_study_cards");

            migrationBuilder.DropTable(
                name: "lo_work_wins");
        }
    }
}
