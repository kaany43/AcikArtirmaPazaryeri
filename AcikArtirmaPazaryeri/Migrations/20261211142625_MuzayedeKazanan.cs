using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AcikArtirmaPazaryeri.Migrations
{
    /// <inheritdoc />
    public partial class MuzayedeKazanan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KazananId",
                table: "Muzayedeler",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Muzayedeler_KazananId",
                table: "Muzayedeler",
                column: "KazananId");

            migrationBuilder.AddForeignKey(
                name: "FK_Muzayedeler_AspNetUsers_KazananId",
                table: "Muzayedeler",
                column: "KazananId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Muzayedeler_AspNetUsers_KazananId",
                table: "Muzayedeler");

            migrationBuilder.DropIndex(
                name: "IX_Muzayedeler_KazananId",
                table: "Muzayedeler");

            migrationBuilder.DropColumn(
                name: "KazananId",
                table: "Muzayedeler");
        }
    }
}
