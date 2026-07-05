using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhatsAppAI.Infrastructure.Data.Migrations
{
    public partial class AgentInteractionLog : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AgentInteractionLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerPhoneNumber = table.Column<string>(type: "text", nullable: false),
                    IncomingMessage = table.Column<string>(type: "text", nullable: false),
                    Intent = table.Column<string>(type: "text", nullable: false),
                    ToolsInvokedJson = table.Column<string>(type: "text", nullable: false),
                    ProductsFound = table.Column<int>(type: "integer", nullable: false),
                    CartItemCount = table.Column<int>(type: "integer", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    SearchMethod = table.Column<string>(type: "text", nullable: false),
                    ResponseMessageCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_AgentInteractionLogs", x => x.Id));

            migrationBuilder.CreateIndex(name: "IX_AgentInteractionLogs_CreatedAt", table: "AgentInteractionLogs", column: "CreatedAt");
            migrationBuilder.CreateIndex(name: "IX_AgentInteractionLogs_CustomerPhoneNumber", table: "AgentInteractionLogs", column: "CustomerPhoneNumber");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AgentInteractionLogs");
        }
    }
}
