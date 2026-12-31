using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGoTransit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_SourceId",
                table: "Alerts");

            migrationBuilder.AddColumn<string>(
                name: "Agency",
                table: "Alerts",
                type: "TEXT",
                nullable: false,
                defaultValue: "TTC");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Alerts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Trips",
                table: "Alerts",
                type: "TEXT",
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_Agency_SourceId",
                table: "Alerts",
                columns: new[] { "Agency", "SourceId" },
                unique: true,
                filter: "\"ClearedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alerts_Agency_SourceId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Agency",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Trips",
                table: "Alerts");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_SourceId",
                table: "Alerts",
                column: "SourceId",
                unique: true,
                filter: "\"ClearedAt\" IS NULL");
        }
    }
}
