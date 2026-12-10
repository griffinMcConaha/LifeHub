using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class StreamingAndGames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mv_game_playtime",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SteamAppId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    TotalMinutes = table.Column<int>(type: "integer", nullable: false),
                    PlayId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_game_playtime", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_game_playtime_mv_plays_PlayId",
                        column: x => x.PlayId,
                        principalTable: "mv_plays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mv_spotify_saved_albums",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SpotifyAlbumId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ArtistName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    TrackCount = table.Column<int>(type: "integer", nullable: false),
                    SavedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_spotify_saved_albums", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_spotify_top",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Range = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    SpotifyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ArtistName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AlbumName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Genres = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_spotify_top", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_streamed_tracks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlayedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SpotifyTrackId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TrackName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AlbumName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SpotifyAlbumId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ArtistName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    AlbumTrackCount = table.Column<int>(type: "integer", nullable: true),
                    PlayId = table.Column<int>(type: "integer", nullable: true),
                    Counted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_streamed_tracks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_streamed_tracks_mv_plays_PlayId",
                        column: x => x.PlayId,
                        principalTable: "mv_plays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mv_game_playtime_Date",
                table: "mv_game_playtime",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_mv_game_playtime_PlayId",
                table: "mv_game_playtime",
                column: "PlayId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_game_playtime_SteamAppId_Date",
                table: "mv_game_playtime",
                columns: new[] { "SteamAppId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mv_spotify_saved_albums_SpotifyAlbumId",
                table: "mv_spotify_saved_albums",
                column: "SpotifyAlbumId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mv_spotify_top_Kind_Range_Rank",
                table: "mv_spotify_top",
                columns: new[] { "Kind", "Range", "Rank" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mv_streamed_tracks_PlayedAt",
                table: "mv_streamed_tracks",
                column: "PlayedAt");

            migrationBuilder.CreateIndex(
                name: "IX_mv_streamed_tracks_PlayId",
                table: "mv_streamed_tracks",
                column: "PlayId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_streamed_tracks_SpotifyTrackId_PlayedAt",
                table: "mv_streamed_tracks",
                columns: new[] { "SpotifyTrackId", "PlayedAt" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mv_game_playtime");

            migrationBuilder.DropTable(
                name: "mv_spotify_saved_albums");

            migrationBuilder.DropTable(
                name: "mv_spotify_top");

            migrationBuilder.DropTable(
                name: "mv_streamed_tracks");
        }
    }
}
