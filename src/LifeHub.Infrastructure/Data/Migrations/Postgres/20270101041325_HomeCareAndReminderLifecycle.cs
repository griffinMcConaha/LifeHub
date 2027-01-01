using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class HomeCareAndReminderLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HomeEffort",
                table: "lo_tasks",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<string>(
                name: "HomeRoom",
                table: "lo_tasks",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RepeatStoppedAt",
                table: "lo_tasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Responsibility",
                table: "lo_tasks",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RepeatAnchor",
                table: "in_reminders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StoppedAt",
                table: "in_reminders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lo_home_storage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Item = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    Room = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Spot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_home_storage", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lo_home_storage_Room",
                table: "lo_home_storage",
                column: "Room");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lo_home_storage");

            migrationBuilder.DropColumn(
                name: "HomeEffort",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "HomeRoom",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatStoppedAt",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "Responsibility",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatAnchor",
                table: "in_reminders");

            migrationBuilder.DropColumn(
                name: "StoppedAt",
                table: "in_reminders");
        }
    }
}
