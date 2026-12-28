using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBuyersAndPackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "buyers",
                schema: "odm_nx_host",
                columns: table => new
                {
                    buyer_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    default_package_selection_policy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buyers", x => x.buyer_id);
                });

            migrationBuilder.CreateTable(
                name: "buyer_manual_policies",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    policy_key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    policy_type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    target_scope = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    is_enabled = table.Column<bool>(type: "bit", nullable: false),
                    target_parameters = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    buyer_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buyer_manual_policies", x => x.id);
                    table.ForeignKey(
                        name: "FK_buyer_manual_policies_buyers_buyer_id",
                        column: x => x.buyer_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "buyers",
                        principalColumn: "buyer_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "buyer_packages",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    package_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    menu_name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    package_code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    buyer_id = table.Column<string>(type: "nvarchar(64)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buyer_packages", x => x.id);
                    table.ForeignKey(
                        name: "FK_buyer_packages_buyers_buyer_id",
                        column: x => x.buyer_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "buyers",
                        principalColumn: "buyer_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "buyer_package_lines",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    line_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    test_item_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    standard_family_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    standard_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    rule_set_ref = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    priority = table.Column<int>(type: "int", nullable: true),
                    is_default = table.Column<bool>(type: "bit", nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    buyer_package_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buyer_package_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_buyer_package_lines_buyer_packages_buyer_package_id",
                        column: x => x.buyer_package_id,
                        principalSchema: "odm_nx_host",
                        principalTable: "buyer_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_buyer_manual_policies_buyer_policy_key",
                schema: "odm_nx_host",
                table: "buyer_manual_policies",
                columns: new[] { "buyer_id", "policy_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_buyer_package_lines_package_line_id",
                schema: "odm_nx_host",
                table: "buyer_package_lines",
                columns: new[] { "buyer_package_id", "line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_buyer_packages_buyer_package_id",
                schema: "odm_nx_host",
                table: "buyer_packages",
                columns: new[] { "buyer_id", "package_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "buyer_manual_policies",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "buyer_package_lines",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "buyer_packages",
                schema: "odm_nx_host");

            migrationBuilder.DropTable(
                name: "buyers",
                schema: "odm_nx_host");
        }
    }
}
