using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCapabilityProviderSelection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "capability_bindings",
                schema: "odm_nx_host",
                table: "test_item_standard_bindings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "required_capabilities",
                schema: "odm_nx_host",
                table: "test_item_requirement_groups",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "capability_bindings",
                schema: "odm_nx_host",
                table: "buyer_package_lines",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "capability_bindings",
                schema: "odm_nx_host",
                table: "test_item_standard_bindings");

            migrationBuilder.DropColumn(
                name: "required_capabilities",
                schema: "odm_nx_host",
                table: "test_item_requirement_groups");

            migrationBuilder.DropColumn(
                name: "capability_bindings",
                schema: "odm_nx_host",
                table: "buyer_package_lines");
        }
    }
}
