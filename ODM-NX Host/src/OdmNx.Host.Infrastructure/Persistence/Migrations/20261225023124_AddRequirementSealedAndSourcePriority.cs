using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequirementSealedAndSourcePriority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "source_precedence",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "source_precedence",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "standards",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "standard_families",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "procedure_profiles",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements");

            migrationBuilder.DropColumn(
                name: "source_precedence",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements");

            migrationBuilder.DropColumn(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements");

            migrationBuilder.DropColumn(
                name: "source_precedence",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements");

            migrationBuilder.DropColumn(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "standards");

            migrationBuilder.DropColumn(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "standard_families");

            migrationBuilder.DropColumn(
                name: "source_priority",
                schema: "odm_nx_host",
                table: "procedure_profiles");
        }
    }
}
