using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AcikArtirmaPazaryeri.Migrations
{
    /// <inheritdoc />
    public partial class OtomatikTeklifVeFavoriler : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OtomatikMi",
                table: "Teklifler",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Favoriler",
                columns: table => new
                {
                    KullaniciId = table.Column<string>(type: "text", nullable: false),
                    MuzayedeId = table.Column<int>(type: "integer", nullable: false),
                    EklenmeZamani = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Favoriler", x => new { x.KullaniciId, x.MuzayedeId });
                    table.ForeignKey(
                        name: "FK_Favoriler_AspNetUsers_KullaniciId",
                        column: x => x.KullaniciId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Favoriler_Muzayedeler_MuzayedeId",
                        column: x => x.MuzayedeId,
                        principalTable: "Muzayedeler",
                        principalColumn: "MuzayedeId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OtomatikTeklifler",
                columns: table => new
                {
                    OtomatikTeklifId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MuzayedeId = table.Column<int>(type: "integer", nullable: false),
                    KullaniciId = table.Column<string>(type: "text", nullable: false),
                    UstSinir = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OlusturmaZamani = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtomatikTeklifler", x => x.OtomatikTeklifId);
                    table.ForeignKey(
                        name: "FK_OtomatikTeklifler_AspNetUsers_KullaniciId",
                        column: x => x.KullaniciId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtomatikTeklifler_Muzayedeler_MuzayedeId",
                        column: x => x.MuzayedeId,
                        principalTable: "Muzayedeler",
                        principalColumn: "MuzayedeId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Favoriler_MuzayedeId",
                table: "Favoriler",
                column: "MuzayedeId");

            migrationBuilder.CreateIndex(
                name: "IX_OtomatikTeklifler_KullaniciId",
                table: "OtomatikTeklifler",
                column: "KullaniciId");

            migrationBuilder.CreateIndex(
                name: "IX_OtomatikTeklifler_MuzayedeId_KullaniciId",
                table: "OtomatikTeklifler",
                columns: new[] { "MuzayedeId", "KullaniciId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Favoriler");

            migrationBuilder.DropTable(
                name: "OtomatikTeklifler");

            migrationBuilder.DropColumn(
                name: "OtomatikMi",
                table: "Teklifler");
        }
    }
}
