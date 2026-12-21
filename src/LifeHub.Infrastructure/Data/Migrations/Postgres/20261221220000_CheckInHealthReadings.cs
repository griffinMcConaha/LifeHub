using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CheckInHealthReadings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnergyFromHealth",
                table: "lo_check_ins",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "HeartRateVariability",
                table: "lo_check_ins",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RestingHeartRate",
                table: "lo_check_ins",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SleepQualityFromHealth",
                table: "lo_check_ins",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EnergyFromHealth",
                table: "lo_check_ins");

            migrationBuilder.DropColumn(
                name: "HeartRateVariability",
                table: "lo_check_ins");

            migrationBuilder.DropColumn(
                name: "RestingHeartRate",
                table: "lo_check_ins");

            migrationBuilder.DropColumn(
                name: "SleepQualityFromHealth",
                table: "lo_check_ins");
        }
    }
}
