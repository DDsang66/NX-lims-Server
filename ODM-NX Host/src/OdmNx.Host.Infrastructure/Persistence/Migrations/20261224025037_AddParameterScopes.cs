using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParameterScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "procedure_profiles",
                schema: "odm_nx_host",
                columns: table => new
                {
                    procedure_profile_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    provided_capabilities = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_profiles", x => x.procedure_profile_id);
                });

            migrationBuilder.CreateTable(
                name: "standard_families",
                schema: "odm_nx_host",
                columns: table => new
                {
                    standard_family_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    provided_capabilities = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standard_families", x => x.standard_family_id);
                });

            migrationBuilder.CreateTable(
                name: "standards",
                schema: "odm_nx_host",
                columns: table => new
                {
                    standard_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    family_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    provided_capabilities = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standards", x => x.standard_id);
                });

            migrationBuilder.CreateTable(
                name: "procedure_profile_parameter_contributions",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    is_default_producer = table.Column<bool>(type: "bit", nullable: false),
                    priority = table.Column<int>(type: "int", nullable: true),
                    required_inputs = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    procedure_profile_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procedure_profile_parameter_contributions", x => x.id);
                    table.ForeignKey(
                        name: "FK_procedure_profile_parameter_contributions_procedure_profiles_procedure_profile_id",
                        column: x => x.procedure_profile_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "procedure_profiles",
                        principalColumn: "procedure_profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "standard_family_parameter_contributions",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    is_default_producer = table.Column<bool>(type: "bit", nullable: false),
                    priority = table.Column<int>(type: "int", nullable: true),
                    required_inputs = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    standard_family_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standard_family_parameter_contributions", x => x.id);
                    table.ForeignKey(
                        name: "FK_standard_family_parameter_contributions_standard_families_standard_family_id",
                        column: x => x.standard_family_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "standard_families",
                        principalColumn: "standard_family_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "standard_parameter_contributions",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    is_default_producer = table.Column<bool>(type: "bit", nullable: false),
                    priority = table.Column<int>(type: "int", nullable: true),
                    required_inputs = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    standard_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standard_parameter_contributions", x => x.id);
                    table.ForeignKey(
                        name: "FK_standard_parameter_contributions_standards_standard_id",
                        column: x => x.standard_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "standards",
                        principalColumn: "standard_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_procedure_profile_parameter_contributions_param_name",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions",
                column: "param_name");

            migrationBuilder.CreateIndex(
                name: "UX_procedure_profile_parameter_contributions_profile_param_name",
                schema: "odm_nx_host",
                table: "procedure_profile_parameter_contributions",
                columns: new[] { "procedure_profile_id", "param_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_standard_family_parameter_contributions_param_name",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions",
                column: "param_name");

            migrationBuilder.CreateIndex(
                name: "UX_standard_family_parameter_contributions_family_param_name",
                schema: "odm_nx_host",
                table: "standard_family_parameter_contributions",
                columns: new[] { "standard_family_id", "param_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_standard_parameter_contributions_param_name",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions",
                column: "param_name");

            migrationBuilder.CreateIndex(
                name: "UX_standard_parameter_contributions_standard_param_name",
                schema: "odm_nx_host",
                table: "standard_parameter_contributions",
                columns: new[] { "standard_id", "param_name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "procedure_profile_parameter_contributions",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "standard_family_parameter_contributions",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "standard_parameter_contributions",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "procedure_profiles",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "standard_families",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "standards",
                schema: "odm_nx_host");
        }
    }
}
