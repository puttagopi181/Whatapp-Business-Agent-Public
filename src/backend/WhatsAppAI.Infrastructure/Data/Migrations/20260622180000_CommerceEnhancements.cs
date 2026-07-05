using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhatsAppAI.Infrastructure.Data.Migrations
{
    public partial class CommerceEnhancements : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ShippingPincode",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConversationId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpectedDeliveryDate",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliverySlot",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PersonalizationNotes",
                table: "OrderItems",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShopSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceAreaLabel = table.Column<string>(type: "text", nullable: false),
                    ServedPincodesJson = table.Column<string>(type: "text", nullable: false),
                    LowStockThreshold = table.Column<int>(type: "integer", nullable: false),
                    OrderCancelWindowMinutes = table.Column<int>(type: "integer", nullable: false),
                    TemplateOrderPacked = table.Column<string>(type: "text", nullable: true),
                    TemplateOrderShipped = table.Column<string>(type: "text", nullable: true),
                    TemplateOrderDelivered = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_ShopSettings", x => x.Id));

            migrationBuilder.CreateTable(
                name: "ProcessedWhatsAppMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<string>(type: "text", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_ProcessedWhatsAppMessages", x => x.Id));

            migrationBuilder.CreateIndex(name: "IX_Orders_ConversationId", table: "Orders", column: "ConversationId");
            migrationBuilder.CreateIndex(name: "IX_ShopSettings_TenantId", table: "ShopSettings", column: "TenantId", unique: true);
            migrationBuilder.CreateIndex(name: "IX_ProcessedWhatsAppMessages_MessageId", table: "ProcessedWhatsAppMessages", column: "MessageId", unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ProcessedWhatsAppMessages");
            migrationBuilder.DropTable(name: "ShopSettings");
            migrationBuilder.DropIndex(name: "IX_Orders_ConversationId", table: "Orders");
            migrationBuilder.DropColumn(name: "ShippingPincode", table: "Orders");
            migrationBuilder.DropColumn(name: "ConversationId", table: "Orders");
            migrationBuilder.DropColumn(name: "ExpectedDeliveryDate", table: "Orders");
            migrationBuilder.DropColumn(name: "DeliverySlot", table: "Orders");
            migrationBuilder.DropColumn(name: "CancelledAt", table: "Orders");
            migrationBuilder.DropColumn(name: "PersonalizationNotes", table: "OrderItems");
        }
    }
}
