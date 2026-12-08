using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsPlatform.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInsights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "insights");

            migrationBuilder.CreateTable(
                name: "market_exposure",
                schema: "insights",
                columns: table => new
                {
                    MarketCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Line = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ClaimCount = table.Column<int>(type: "integer", nullable: false),
                    ReserveTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_market_exposure", x => new { x.MarketCode, x.Line, x.Status });
                });

            migrationBuilder.CreateTable(
                name: "officer_daily_performance",
                schema: "insights",
                columns: table => new
                {
                    OfficerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    MarketCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ClosedCount = table.Column<int>(type: "integer", nullable: false),
                    ApprovedCount = table.Column<int>(type: "integer", nullable: false),
                    RejectedCount = table.Column<int>(type: "integer", nullable: false),
                    DecisionCount = table.Column<int>(type: "integer", nullable: false),
                    TotalDecisionSeconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_officer_daily_performance", x => new { x.OfficerId, x.Date });
                });

            migrationBuilder.CreateTable(
                name: "officer_workload",
                schema: "insights",
                columns: table => new
                {
                    MarketCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OfficerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OpenCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_officer_workload", x => new { x.MarketCode, x.OfficerId, x.Status });
                });

            migrationBuilder.CreateTable(
                name: "processed_events",
                schema: "insights",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_processed_events", x => x.EventId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "market_exposure",
                schema: "insights");

            migrationBuilder.DropTable(
                name: "officer_daily_performance",
                schema: "insights");

            migrationBuilder.DropTable(
                name: "officer_workload",
                schema: "insights");

            migrationBuilder.DropTable(
                name: "processed_events",
                schema: "insights");
        }
    }
}
