using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhatsAppAI.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderTrackingAndStatusHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryContactPhone",
                table: "Orders",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientName",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingId",
                table: "Orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderStatusUpdates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    NewStatus = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Comment = table.Column<string>(type: "text", nullable: true),
                    TrackingId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NotificationSent = table.Column<bool>(type: "boolean", nullable: false),
                    NotifiedPhoneNumbers = table.Column<string>(type: "text", nullable: true),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderStatusUpdates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderStatusUpdates_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_DeliveryContactPhone",
                table: "Orders",
                column: "DeliveryContactPhone");

            migrationBuilder.CreateIndex(
                name: "IX_OrderStatusUpdates_CreatedAt",
                table: "OrderStatusUpdates",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_OrderStatusUpdates_OrderId",
                table: "OrderStatusUpdates",
                column: "OrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderStatusUpdates");

            migrationBuilder.DropIndex(
                name: "IX_Orders_DeliveryContactPhone",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryContactPhone",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RecipientName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TrackingId",
                table: "Orders");
        }
    }
}
