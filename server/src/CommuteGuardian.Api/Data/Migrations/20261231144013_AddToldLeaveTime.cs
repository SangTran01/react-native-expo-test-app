using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddToldLeaveTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LeaveAt",
                table: "SentNotifications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MovedSince",
                table: "SentNotifications",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LeaveAt",
                table: "SentNotifications");

            migrationBuilder.DropColumn(
                name: "MovedSince",
                table: "SentNotifications");
        }
    }
}
