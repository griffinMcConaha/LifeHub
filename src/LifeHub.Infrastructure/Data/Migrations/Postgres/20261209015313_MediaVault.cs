using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LifeHub.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class MediaVault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "api_tokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_tokens", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "app_settings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_settings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "backup_runs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: true),
                    Destination = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_runs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_artists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    SortName = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Bio = table.Column<string>(type: "text", nullable: true),
                    MusicBrainzId = table.Column<Guid>(type: "uuid", nullable: true),
                    DiscogsId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_artists", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_genres",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_genres", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_match_queue",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PhotoPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_match_queue", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_releases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    MediaType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Platform = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    Country = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    LabelName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CatalogNumber = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Barcode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CoverPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MusicBrainzReleaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    DiscogsReleaseId = table.Column<int>(type: "integer", nullable: true),
                    GroupId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsSample = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_releases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_shelf_sessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Shelf = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DefaultMediaCondition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    DefaultSleeveCondition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CheckRunout = table.Column<bool>(type: "boolean", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_shelf_sessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mv_media",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Format = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SideNames = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_media", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_media_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_price_snapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Condition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Low = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Suggested = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    High = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_price_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_price_snapshots_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_release_artists",
                columns: table => new
                {
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    ArtistId = table.Column<int>(type: "integer", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_release_artists", x => new { x.ReleaseId, x.ArtistId, x.Role });
                    table.ForeignKey(
                        name: "FK_mv_release_artists_mv_artists_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "mv_artists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mv_release_artists_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_release_genres",
                columns: table => new
                {
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    GenreId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_release_genres", x => new { x.ReleaseId, x.GenreId });
                    table.ForeignKey(
                        name: "FK_mv_release_genres_mv_genres_GenreId",
                        column: x => x.GenreId,
                        principalTable: "mv_genres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_mv_release_genres_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_release_identifiers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Value = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_release_identifiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_release_identifiers_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_wishlist",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    Priority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    AddedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BoughtAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_wishlist", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_wishlist_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_copies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    MediaCondition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SleeveCondition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    GradingNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Shelf = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PurchaseDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PricePaid = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    Store = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Rating = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SleevePhotoPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    LabelPhotoPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RunoutPhotoPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AddedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ShelfSessionId = table.Column<int>(type: "integer", nullable: true),
                    DiscogsInstanceId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_copies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_copies_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_mv_copies_mv_shelf_sessions_ShelfSessionId",
                        column: x => x.ShelfSessionId,
                        principalTable: "mv_shelf_sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mv_tracks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MediumId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Side = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    LengthSeconds = table.Column<int>(type: "integer", nullable: true),
                    Sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_tracks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_tracks_mv_media_MediumId",
                        column: x => x.MediumId,
                        principalTable: "mv_media",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_copy_runout_readings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CopyId = table.Column<int>(type: "integer", nullable: false),
                    Side = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    MatchedIdentifierId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_copy_runout_readings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_copy_runout_readings_mv_copies_CopyId",
                        column: x => x.CopyId,
                        principalTable: "mv_copies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_mv_copy_runout_readings_mv_release_identifiers_MatchedIdent~",
                        column: x => x.MatchedIdentifierId,
                        principalTable: "mv_release_identifiers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mv_plays",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReleaseId = table.Column<int>(type: "integer", nullable: false),
                    CopyId = table.Column<int>(type: "integer", nullable: true),
                    PlayedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_plays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mv_plays_mv_copies_CopyId",
                        column: x => x.CopyId,
                        principalTable: "mv_copies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_mv_plays_mv_releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "mv_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mv_favorite_tracks",
                columns: table => new
                {
                    TrackId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mv_favorite_tracks", x => x.TrackId);
                    table.ForeignKey(
                        name: "FK_mv_favorite_tracks_mv_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "mv_tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_api_tokens_Hash",
                table: "api_tokens",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mv_artists_DiscogsId",
                table: "mv_artists",
                column: "DiscogsId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_artists_MusicBrainzId",
                table: "mv_artists",
                column: "MusicBrainzId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_artists_Name",
                table: "mv_artists",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_mv_copies_DiscogsInstanceId",
                table: "mv_copies",
                column: "DiscogsInstanceId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_copies_ReleaseId",
                table: "mv_copies",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_copies_ShelfSessionId",
                table: "mv_copies",
                column: "ShelfSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_copy_runout_readings_CopyId",
                table: "mv_copy_runout_readings",
                column: "CopyId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_copy_runout_readings_MatchedIdentifierId",
                table: "mv_copy_runout_readings",
                column: "MatchedIdentifierId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_genres_Name",
                table: "mv_genres",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mv_media_ReleaseId",
                table: "mv_media",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_plays_CopyId",
                table: "mv_plays",
                column: "CopyId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_plays_PlayedAt",
                table: "mv_plays",
                column: "PlayedAt");

            migrationBuilder.CreateIndex(
                name: "IX_mv_plays_ReleaseId",
                table: "mv_plays",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_price_snapshots_ReleaseId_CheckedAt",
                table: "mv_price_snapshots",
                columns: new[] { "ReleaseId", "CheckedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_mv_release_artists_ArtistId",
                table: "mv_release_artists",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_release_genres_GenreId",
                table: "mv_release_genres",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_release_identifiers_ReleaseId",
                table: "mv_release_identifiers",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_releases_Barcode",
                table: "mv_releases",
                column: "Barcode");

            migrationBuilder.CreateIndex(
                name: "IX_mv_releases_DiscogsReleaseId",
                table: "mv_releases",
                column: "DiscogsReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_releases_GroupId",
                table: "mv_releases",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_releases_MusicBrainzReleaseId",
                table: "mv_releases",
                column: "MusicBrainzReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_tracks_MediumId",
                table: "mv_tracks",
                column: "MediumId");

            migrationBuilder.CreateIndex(
                name: "IX_mv_wishlist_ReleaseId",
                table: "mv_wishlist",
                column: "ReleaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "api_tokens");

            migrationBuilder.DropTable(
                name: "app_settings");

            migrationBuilder.DropTable(
                name: "backup_runs");

            migrationBuilder.DropTable(
                name: "mv_copy_runout_readings");

            migrationBuilder.DropTable(
                name: "mv_favorite_tracks");

            migrationBuilder.DropTable(
                name: "mv_match_queue");

            migrationBuilder.DropTable(
                name: "mv_plays");

            migrationBuilder.DropTable(
                name: "mv_price_snapshots");

            migrationBuilder.DropTable(
                name: "mv_release_artists");

            migrationBuilder.DropTable(
                name: "mv_release_genres");

            migrationBuilder.DropTable(
                name: "mv_wishlist");

            migrationBuilder.DropTable(
                name: "mv_release_identifiers");

            migrationBuilder.DropTable(
                name: "mv_tracks");

            migrationBuilder.DropTable(
                name: "mv_copies");

            migrationBuilder.DropTable(
                name: "mv_artists");

            migrationBuilder.DropTable(
                name: "mv_genres");

            migrationBuilder.DropTable(
                name: "mv_media");

            migrationBuilder.DropTable(
                name: "mv_shelf_sessions");

            migrationBuilder.DropTable(
                name: "mv_releases");
        }
    }
}
