using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommuteGuardian.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLineDirections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Lines",
                table: "Commutes",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

            // Lines were stored as ["ttc-1"] and are now [{"LineId":"ttc-1","Direction":null}].
            migrationBuilder.Sql("""
                UPDATE "Commutes" SET "Lines" = (
                    SELECT json_group_array(json_object('LineId', value, 'Direction', NULL))
                    FROM json_each("Commutes"."Lines"))
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Commutes" SET "Lines" = (
                    SELECT json_group_array(json_extract(value, '$.LineId'))
                    FROM json_each("Commutes"."Lines"))
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Lines",
                table: "Commutes",
                type: "TEXT",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);
        }
    }
}
