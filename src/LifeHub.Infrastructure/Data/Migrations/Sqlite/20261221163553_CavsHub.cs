using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class CavsHub : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cv_events",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    StartsUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndsUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Place = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    Going = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cv_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cv_games",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    NbaGameId = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    TipOffUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TimeTbd = table.Column<bool>(type: "INTEGER", nullable: false),
                    Opponent = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    OpponentCode = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    Label = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    InPlan = table.Column<bool>(type: "INTEGER", nullable: false),
                    Plan = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    GoneFromScheduleAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cv_games", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cv_events_StartsUtc",
                table: "cv_events",
                column: "StartsUtc");

            migrationBuilder.CreateIndex(
                name: "IX_cv_games_NbaGameId",
                table: "cv_games",
                column: "NbaGameId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cv_games_TipOffUtc",
                table: "cv_games",
                column: "TipOffUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cv_events");

            migrationBuilder.DropTable(
                name: "cv_games");
        }
    }
}
