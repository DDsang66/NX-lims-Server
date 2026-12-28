using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicationsAndPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applicability_policies",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    policy_key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    scope_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    scope_key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    target_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    target_key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    condition_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    reason_code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    reason_text = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applicability_policies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "requirement_policies",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    policy_key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    scope_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    scope_key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    rule_set_publication_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    is_enabled = table.Column<bool>(type: "bit", nullable: false),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_requirement_policies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rule_set_publications",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    scope_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    scope_key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    schema_version = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    reference = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    rule_set_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    content_hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    published_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    published_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    activated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    activated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rule_set_publications", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_item_standard_bindings",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    test_item_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    standard_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    standard_family_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    supplement_rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    producer_preference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    priority = table.Column<int>(type: "int", nullable: true),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    effective_date_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_item_standard_bindings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_item_standard_binding_requirements",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    is_required = table.Column<bool>(type: "bit", nullable: false),
                    missing_policy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    default_value = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    source_preference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    binding_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_item_standard_binding_requirements", x => x.id);
                    table.ForeignKey(
                        name: "FK_test_item_standard_binding_requirements_test_item_standard_bindings_binding_id",
                        column: x => x.binding_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "test_item_standard_bindings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_applicability_policies_scope_key_version",
                schema: "odm_nx_host",
                table: "applicability_policies",
                columns: new[] { "scope_type", "scope_key", "policy_key", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_requirement_policies_publication_id",
                schema: "odm_nx_host",
                table: "requirement_policies",
                column: "rule_set_publication_id");

            migrationBuilder.CreateIndex(
                name: "UX_requirement_policies_scope_key",
                schema: "odm_nx_host",
                table: "requirement_policies",
                columns: new[] { "scope_type", "scope_key", "policy_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rule_set_publications_scope_status",
                schema: "odm_nx_host",
                table: "rule_set_publications",
                columns: new[] { "scope_type", "scope_key", "status" });

            migrationBuilder.CreateIndex(
                name: "UX_rule_set_publications_reference",
                schema: "odm_nx_host",
                table: "rule_set_publications",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_binding_requirements_param_name",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements",
                column: "param_name");

            migrationBuilder.CreateIndex(
                name: "UX_binding_requirements_binding_param_name",
                schema: "odm_nx_host",
                table: "test_item_standard_binding_requirements",
                columns: new[] { "binding_id", "param_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_test_item_standard_bindings_test_item_id",
                schema: "odm_nx_host",
                table: "test_item_standard_bindings",
                column: "test_item_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "applicability_policies",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "requirement_policies",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "rule_set_publications",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "test_item_standard_binding_requirements",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "test_item_standard_bindings",
                schema: "odm_nx_host");
        }
    }
}
