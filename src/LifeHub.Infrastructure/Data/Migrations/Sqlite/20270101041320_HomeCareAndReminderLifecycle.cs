using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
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
                type: "TEXT",
                maxLength: 12,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<string>(
                name: "HomeRoom",
                table: "lo_tasks",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RepeatStoppedAt",
                table: "lo_tasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Responsibility",
                table: "lo_tasks",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RepeatAnchor",
                table: "in_reminders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StoppedAt",
                table: "in_reminders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lo_home_storage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Item = table.Column<string>(type: "TEXT", maxLength: 140, nullable: false),
                    Room = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Spot = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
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
