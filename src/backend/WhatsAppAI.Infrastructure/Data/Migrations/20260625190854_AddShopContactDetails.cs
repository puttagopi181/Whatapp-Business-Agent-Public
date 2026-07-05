using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhatsAppAI.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddShopContactDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ShopAddress",
                table: "ShopSettings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShopPhone",
                table: "ShopSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShopAddress",
                table: "ShopSettings");

            migrationBuilder.DropColumn(
                name: "ShopPhone",
                table: "ShopSettings");
        }
    }
}
