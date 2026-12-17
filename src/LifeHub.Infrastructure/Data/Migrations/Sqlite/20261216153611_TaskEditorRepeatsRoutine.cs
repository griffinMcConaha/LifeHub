using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class TaskEditorRepeatsRoutine : Migration
    {
        /// <inheritdoc />
        // Existing tasks don't repeat: "None", every 1, on a schedule (not the empty defaults EF would write).
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GoalId",
                table: "lo_tasks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RepeatAnchor",
                table: "lo_tasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatEvery",
                table: "lo_tasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "RepeatFrom",
                table: "lo_tasks",
                type: "TEXT",
                maxLength: 12,
                nullable: false,
                defaultValue: "Schedule");

            migrationBuilder.AddColumn<string>(
                name: "RepeatUnit",
                table: "lo_tasks",
                type: "TEXT",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<int>(
                name: "RepeatedFromId",
                table: "lo_tasks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lo_routine_blocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Days = table.Column<int>(type: "INTEGER", nullable: false),
                    Start = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    End = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    Archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_routine_blocks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_GoalId",
                table: "lo_tasks",
                column: "GoalId");

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_RepeatedFromId",
                table: "lo_tasks",
                column: "RepeatedFromId");

            migrationBuilder.AddForeignKey(
                name: "FK_lo_tasks_lo_goals_GoalId",
                table: "lo_tasks",
                column: "GoalId",
                principalTable: "lo_goals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_lo_tasks_lo_goals_GoalId",
                table: "lo_tasks");

            migrationBuilder.DropTable(
                name: "lo_routine_blocks");

            migrationBuilder.DropIndex(
                name: "IX_lo_tasks_GoalId",
                table: "lo_tasks");

            migrationBuilder.DropIndex(
                name: "IX_lo_tasks_RepeatedFromId",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "GoalId",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatAnchor",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatEvery",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatFrom",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatUnit",
                table: "lo_tasks");

            migrationBuilder.DropColumn(
                name: "RepeatedFromId",
                table: "lo_tasks");
        }
    }
}
