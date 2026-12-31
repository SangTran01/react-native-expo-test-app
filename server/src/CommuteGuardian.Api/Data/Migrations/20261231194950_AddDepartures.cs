using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ArriveAt",
                table: "SentNotifications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Departure",
                table: "Commutes",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArriveAt",
                table: "SentNotifications");

            migrationBuilder.DropColumn(
                name: "Departure",
                table: "Commutes");
        }
    }
}
