using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class Closet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cl_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Color = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    SecondColor = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Pattern = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Brand = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    Size = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Material = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    PhotoPath = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    PhotoReadAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TagPhotoPath = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    TagReadAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReadAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    Unsure = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Checked = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cl_items", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cl_items");
        }
    }
}
