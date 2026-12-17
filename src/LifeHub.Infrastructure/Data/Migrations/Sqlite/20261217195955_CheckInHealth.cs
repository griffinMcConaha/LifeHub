using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class CheckInHealth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "HealthUpdatedAt",
                table: "lo_check_ins",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MovementFromHealth",
                table: "lo_check_ins",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SleepFromHealth",
                table: "lo_check_ins",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HealthUpdatedAt",
                table: "lo_check_ins");

            migrationBuilder.DropColumn(
                name: "MovementFromHealth",
                table: "lo_check_ins");

            migrationBuilder.DropColumn(
                name: "SleepFromHealth",
                table: "lo_check_ins");
        }
    }
}
