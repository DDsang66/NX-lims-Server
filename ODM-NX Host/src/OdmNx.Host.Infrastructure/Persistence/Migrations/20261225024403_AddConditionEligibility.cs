using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConditionEligibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements");

            migrationBuilder.DropColumn(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements");

            migrationBuilder.DropColumn(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions");

            migrationBuilder.DropColumn(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions");

            migrationBuilder.DropColumn(
                name: "is_eligible_as_condition",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions");
        }
    }
}
