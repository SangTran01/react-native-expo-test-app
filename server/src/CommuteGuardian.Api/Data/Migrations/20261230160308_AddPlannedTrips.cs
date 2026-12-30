using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlannedTrips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Commutes saved before trips could be planned have no stops.
            migrationBuilder.Sql("""
                UPDATE "Commutes" SET "Lines" = (
                    SELECT json_group_array(json_set(value, '$.StopIds', json('[]')))
                    FROM json_each("Commutes"."Lines"))
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earlier version ignores the extra values.
        }
    }
}
