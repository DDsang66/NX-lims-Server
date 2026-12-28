using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParameterContributionSealed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions");

            migrationBuilder.DropColumn(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions");

            migrationBuilder.DropColumn(
                name: "is_sealed",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions");
        }
    }
}
