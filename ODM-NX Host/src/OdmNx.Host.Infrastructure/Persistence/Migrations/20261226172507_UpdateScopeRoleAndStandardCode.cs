using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateScopeRoleAndStandardCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "role",
                schema: "odm_nx_host",
                table: "standards");

            migrationBuilder.DropColumn(
                name: "role",
                schema: "odm_nx_host",
                table: "standard_families");

            migrationBuilder.DropColumn(
                name: "role",
                schema: "odm_nx_host",
                table: "procedure_profiles");

            migrationBuilder.AddColumn<string>(
                name: "standard_code",
                schema: "odm_nx_host",
                table: "standards",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "UX_standards_standard_code",
                schema: "odm_nx_host",
                table: "standards",
                column: "standard_code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_standards_standard_code",
                schema: "odm_nx_host",
                table: "standards");

            migrationBuilder.DropColumn(
                name: "standard_code",
                schema: "odm_nx_host",
                table: "standards");

            migrationBuilder.AddColumn<string>(
                name: "role",
                schema: "odm_nx_host",
                table: "standards",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "role",
                schema: "odm_nx_host",
                table: "standard_families",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "role",
                schema: "odm_nx_host",
                table: "procedure_profiles",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");
        }
    }
}
