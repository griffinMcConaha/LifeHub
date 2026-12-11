using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CopyLoans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mv_copy_loans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CopyId = table.Column<int>(type: "integer", nullable: false),
                    Borrower = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    DueBack = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_copy_loans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_copy_loans_mv_copies_CopyId",
                        column: x => x.CopyId,
                        principalTable: "mv_copies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mv_copy_loans_CopyId_ReturnedOn",
                table: "mv_copy_loans",
                columns: new[] { "CopyId", "ReturnedOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mv_copy_loans");
        }
    }
}
