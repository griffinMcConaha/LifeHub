using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class LifeOs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lo_check_ins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    SleepHours = table.Column<decimal>(type: "TEXT", precision: 4, scale: 1, nullable: true),
                    SleepQuality = table.Column<int>(type: "INTEGER", nullable: true),
                    Energy = table.Column<int>(type: "INTEGER", nullable: true),
                    Mood = table.Column<int>(type: "INTEGER", nullable: true),
                    MovementMinutes = table.Column<int>(type: "INTEGER", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_check_ins", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_habits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    TargetPerWeek = table.Column<int>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    Archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_habits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_projects",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    State = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    NextMilestone = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    TargetDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ProjectType = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_projects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_schedule_blocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    StartUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Focus = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    Energy = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    Skipped = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_schedule_blocks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_weekly_reviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    WeekOf = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Skipped = table.Column<bool>(type: "INTEGER", nullable: false),
                    Priority1 = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Priority2 = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Priority3 = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_weekly_reviews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lo_habit_logs",
                columns: table => new
                {
                    HabitId = table.Column<int>(type: "INTEGER", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_habit_logs", x => new { x.HabitId, x.Date });
                    table.ForeignKey(
                        name: "FK_lo_habit_logs_lo_habits_HabitId",
                        column: x => x.HabitId,
                        principalTable: "lo_habits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lo_goals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Cadence = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Direction = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Target = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ProjectId = table.Column<int>(type: "INTEGER", nullable: true),
                    FinanceGoal = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_goals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lo_goals_lo_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "lo_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "lo_project_steps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProjectId = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Phase = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    State = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Deliverable = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    EstimatedHours = table.Column<decimal>(type: "TEXT", precision: 6, scale: 2, nullable: true),
                    TargetDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_project_steps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lo_project_steps_lo_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "lo_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lo_tasks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Area = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    State = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Priority = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    PlannedFor = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    EstimateMinutes = table.Column<int>(type: "INTEGER", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Link = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    WaitingOn = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    ProjectId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ImportKey = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lo_tasks_lo_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "lo_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "lo_goal_entries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GoalId = table.Column<int>(type: "INTEGER", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lo_goal_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lo_goal_entries_lo_goals_GoalId",
                        column: x => x.GoalId,
                        principalTable: "lo_goals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lo_check_ins_Date",
                table: "lo_check_ins",
                column: "Date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lo_check_ins_ImportKey",
                table: "lo_check_ins",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_goal_entries_GoalId_Date",
                table: "lo_goal_entries",
                columns: new[] { "GoalId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_lo_goals_ImportKey",
                table: "lo_goals",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_goals_ProjectId",
                table: "lo_goals",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_lo_project_steps_ImportKey",
                table: "lo_project_steps",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_project_steps_ProjectId",
                table: "lo_project_steps",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_lo_projects_ImportKey",
                table: "lo_projects",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_schedule_blocks_ImportKey",
                table: "lo_schedule_blocks",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_schedule_blocks_StartUtc",
                table: "lo_schedule_blocks",
                column: "StartUtc");

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_ImportKey",
                table: "lo_tasks",
                column: "ImportKey");

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_PlannedFor",
                table: "lo_tasks",
                column: "PlannedFor");

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_ProjectId",
                table: "lo_tasks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_lo_tasks_State",
                table: "lo_tasks",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_lo_weekly_reviews_WeekOf",
                table: "lo_weekly_reviews",
                column: "WeekOf",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lo_check_ins");

            migrationBuilder.DropTable(
                name: "lo_goal_entries");

            migrationBuilder.DropTable(
                name: "lo_habit_logs");

            migrationBuilder.DropTable(
                name: "lo_project_steps");

            migrationBuilder.DropTable(
                name: "lo_schedule_blocks");

            migrationBuilder.DropTable(
                name: "lo_tasks");

            migrationBuilder.DropTable(
                name: "lo_weekly_reviews");

            migrationBuilder.DropTable(
                name: "lo_goals");

            migrationBuilder.DropTable(
                name: "lo_habits");

            migrationBuilder.DropTable(
                name: "lo_projects");
        }
    }
}
