using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Totem.Infra.Migrations
{
    /// <inheritdoc />
    public partial class RemoveServiceTypeTicketPrefix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServiceTypes_TicketPrefix",
                schema: "Totem",
                table: "ServiceTypes");

            migrationBuilder.DropColumn(
                name: "TicketPrefix",
                schema: "Totem",
                table: "ServiceTypes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TicketPrefix",
                schema: "Totem",
                table: "ServiceTypes",
                type: "varchar(100)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceTypes_TicketPrefix",
                schema: "Totem",
                table: "ServiceTypes",
                column: "TicketPrefix");
        }
    }
}
