using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RequestManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OptimizeCreatedAtSearchIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServiceRequests_CreatedAt",
                table: "ServiceRequests");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_CreatedAt_Id",
                table: "ServiceRequests",
                columns: new[] { "CreatedAt", "Id" },
                descending: new[] { true, true })
                .Annotation("SqlServer:Include", new[] { "Title", "OrganizationName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServiceRequests_CreatedAt_Id",
                table: "ServiceRequests");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_CreatedAt",
                table: "ServiceRequests",
                column: "CreatedAt");
        }
    }
}
