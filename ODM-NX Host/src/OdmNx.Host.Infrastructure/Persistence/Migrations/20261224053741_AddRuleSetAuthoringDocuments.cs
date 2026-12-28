using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRuleSetAuthoringDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rule_set_authoring_documents",
                schema: "odm_nx_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    rule_set_publication_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    source_format = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    source_text = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    template_text = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    source_schema_version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    compiler_version = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    updated_by = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rule_set_authoring_documents", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_rule_set_authoring_documents_publication_id",
                schema: "odm_nx_host",
                table: "rule_set_authoring_documents",
                column: "rule_set_publication_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rule_set_authoring_documents",
                schema: "odm_nx_host");
        }
    }
}
