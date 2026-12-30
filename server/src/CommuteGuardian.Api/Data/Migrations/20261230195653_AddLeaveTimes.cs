using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsReminder",
                table: "SentNotifications",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Arrival",
                table: "Commutes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemindMinutes",
                table: "Commutes",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsReminder",
                table: "SentNotifications");

            migrationBuilder.DropColumn(
                name: "Arrival",
                table: "Commutes");

            migrationBuilder.DropColumn(
                name: "RemindMinutes",
                table: "Commutes");
        }
    }
}
