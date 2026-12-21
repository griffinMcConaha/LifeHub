using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class PriceWatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mv_price_watches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TargetPrice = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    ReleaseId = table.Column<int>(type: "INTEGER", nullable: true),
                    SteamAppId = table.Column<int>(type: "INTEGER", nullable: true),
                    SearchWords = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Price = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: true),
                    PriceSource = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    PriceUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    PriceDetail = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CheckProblem = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    AlertedPrice = table.Column<decimal>(type: "TEXT", precision: 10, scale: 2, nullable: true),
                    AlertedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AddedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_price_watches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_price_watches_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mv_price_watches_ReleaseId",
                table: "mv_price_watches",
                column: "ReleaseId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mv_price_watches");
        }
    }
}
