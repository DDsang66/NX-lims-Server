using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdmNx.Host.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEvaluationRunStore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "evaluation_runs",
                schema: "odm_nx_host",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    test_item_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    buyer_id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    standard_ids_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    validation_status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    requires_manual_review = table.Column<bool>(type: "bit", nullable: false),
                    external_reference = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    record_version = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    request_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    result_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    trace_truncated = table.Column<bool>(type: "bit", nullable: false),
                    evaluated_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    stored_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluation_runs", x => x.run_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_runs_buyer_id",
                schema: "odm_nx_host",
                table: "evaluation_runs",
                column: "buyer_id");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_runs_evaluated_at_utc",
                schema: "odm_nx_host",
                table: "evaluation_runs",
                column: "evaluated_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_runs_external_reference",
                schema: "odm_nx_host",
                table: "evaluation_runs",
                column: "external_reference");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_runs_test_item_id",
                schema: "odm_nx_host",
                table: "evaluation_runs",
                column: "test_item_id");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_runs_validation_review",
                schema: "odm_nx_host",
                table: "evaluation_runs",
                columns: new[] { "validation_status", "requires_manual_review" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "evaluation_runs",
                schema: "odm_nx_host");
        }
    }
}
