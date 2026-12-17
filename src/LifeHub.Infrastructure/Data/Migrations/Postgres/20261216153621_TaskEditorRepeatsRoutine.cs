using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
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
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RepeatAnchor",
                table: "lo_tasks",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatEvery",
                table: "lo_tasks",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "RepeatFrom",
                table: "lo_tasks",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Schedule");

            migrationBuilder.AddColumn<string>(
                name: "RepeatUnit",
                table: "lo_tasks",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<int>(
                name: "RepeatedFromId",
                table: "lo_tasks",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lo_routine_blocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Days = table.Column<int>(type: "integer", nullable: false),
                    Start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    End = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Area = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Archived = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
