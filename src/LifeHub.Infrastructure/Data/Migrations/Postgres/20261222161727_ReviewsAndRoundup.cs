using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class ReviewsAndRoundup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SkillKey",
                table: "lo_learning_sessions",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "in_roundup_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Hobby = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Feed = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Title = table.Column<string>(type: "character varying(301)", maxLength: 301, nullable: false),
                    Url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Summary = table.Column<string>(type: "character varying(301)", maxLength: 301, nullable: true),
                    FetchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Dismissed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_in_roundup_items", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_in_roundup_items_FetchedAt",
                table: "in_roundup_items",
                column: "FetchedAt");

            migrationBuilder.CreateIndex(
                name: "IX_in_roundup_items_Url",
                table: "in_roundup_items",
                column: "Url",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "in_roundup_items");

            migrationBuilder.DropColumn(
                name: "SkillKey",
                table: "lo_learning_sessions");
        }
    }
}
