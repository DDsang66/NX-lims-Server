using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialHostSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "odm_nx_host");

            migrationBuilder.CreateTable(
                name: "param_definitions",
                schema: "odm_nx_host",
                columns: table => new
                {
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    value_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    unit = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    precision = table.Column<int>(type: "int", nullable: true),
                    display_name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    allowed_values = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_param_definitions", x => x.param_name);
                    table.CheckConstraint("CK_param_definitions_precision", "[precision] IS NULL OR ([precision] >= 0 AND [precision] <= 28)");
                });

            migrationBuilder.CreateTable(
                name: "test_items",
                schema: "odm_nx_host",
                columns: table => new
                {
                    test_item_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    name_en = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    name_chn = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    test_group = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    is_feasible = table.Column<bool>(type: "bit", nullable: false),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_items", x => x.test_item_id);
                });

            migrationBuilder.CreateTable(
                name: "test_item_requirement_groups",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    group_key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    activation_condition_json = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: true),
                    test_item_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_item_requirement_groups", x => x.id);
                    table.ForeignKey(
                        name: "FK_test_item_requirement_groups_test_items_test_item_id",
                        column: x => x.test_item_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "test_items",
                        principalColumn: "test_item_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "test_item_parameter_requirements",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    param_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    is_required = table.Column<bool>(type: "bit", nullable: false),
                    missing_policy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    default_value = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    source_preference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    requirement_group_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_item_parameter_requirements", x => x.id);
                    table.ForeignKey(
                        name: "FK_test_item_parameter_requirements_test_item_requirement_groups_requirement_group_id",
                        column: x => x.requirement_group_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "test_item_requirement_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_test_item_parameter_requirements_param_name",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements",
                column: "param_name");

            migrationBuilder.CreateIndex(
                name: "UX_test_item_parameter_requirements_group_param_name",
                schema: "odm_nx_host",
                table: "test_item_parameter_requirements",
                columns: new[] { "requirement_group_id", "param_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_test_item_requirement_groups_test_item_group_key",
                schema: "odm_nx_host",
                table: "test_item_requirement_groups",
                columns: new[] { "test_item_id", "group_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "param_definitions",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "test_item_parameter_requirements",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "test_item_requirement_groups",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "test_items",
                schema: "odm_nx_host");
        }
    }
}
