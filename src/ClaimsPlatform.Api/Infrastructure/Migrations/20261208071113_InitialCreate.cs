using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClaimsPlatform.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "claims");

            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateSequence(
                name: "claim_number_seq",
                schema: "claims");

            migrationBuilder.CreateTable(
                name: "markets",
                schema: "claims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    TimeZone = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_markets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MarketId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.Id);
                    table.ForeignKey(
                        name: "FK_users_markets_MarketId",
                        column: x => x.MarketId,
                        principalSchema: "claims",
                        principalTable: "markets",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "claims",
                schema: "claims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('claims.claim_number_seq')"),
                    ClaimantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MarketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Line = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IncidentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IncidentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Location = table.Column<string>(type: "text", nullable: false),
                    AmountClaimed = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PolicyNumber = table.Column<string>(type: "text", nullable: false),
                    VehicleRegistration = table.Column<string>(type: "text", nullable: true),
                    PropertyAddress = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AssignedOfficerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrentReserve = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ApprovedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    RejectionReasonCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    RejectionNote = table.Column<string>(type: "text", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IdempotencyKey = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_claims_markets_MarketId",
                        column: x => x.MarketId,
                        principalSchema: "claims",
                        principalTable: "markets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claims_users_AssignedOfficerId",
                        column: x => x.AssignedOfficerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_claims_users_ClaimantId",
                        column: x => x.ClaimantId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_status_history",
                schema: "claims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ToStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorRole = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "text", nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_claim_status_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_claim_status_history_claims_ClaimId",
                        column: x => x.ClaimId,
                        principalSchema: "claims",
                        principalTable: "claims",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_claim_status_history_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "claims",
                table: "markets",
                columns: new[] { "Id", "Code", "Currency", "Name", "TimeZone" },
                values: new object[,]
                {
                    { new Guid("10000000-0000-0000-0000-000000000001"), "MKT-A", "USD", "Market A", "America/New_York" },
                    { new Guid("10000000-0000-0000-0000-000000000002"), "MKT-B", "EUR", "Market B", "Europe/Berlin" },
                    { new Guid("10000000-0000-0000-0000-000000000003"), "MKT-C", "GBP", "Market C", "Europe/London" },
                    { new Guid("10000000-0000-0000-0000-000000000004"), "MKT-D", "SGD", "Market D", "Asia/Singapore" },
                    { new Guid("10000000-0000-0000-0000-000000000005"), "MKT-E", "AUD", "Market E", "Australia/Sydney" },
                    { new Guid("10000000-0000-0000-0000-000000000006"), "MKT-F", "CAD", "Market F", "America/Toronto" }
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "users",
                columns: new[] { "Id", "DisplayName", "Email", "MarketId", "Role" },
                values: new object[,]
                {
                    { new Guid("20000000-0000-0000-0000-000000000001"), "Claimant One", "claimant.one@example.test", null, "Claimant" },
                    { new Guid("20000000-0000-0000-0000-000000000002"), "Claimant Two", "claimant.two@example.test", null, "Claimant" },
                    { new Guid("20000000-0000-0000-0000-000000000091"), "Manager One", "manager.one@example.test", null, "Manager" },
                    { new Guid("20000000-0000-0000-0000-000000000011"), "Officer A1", "officer.a1@example.test", new Guid("10000000-0000-0000-0000-000000000001"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000012"), "Officer A2", "officer.a2@example.test", new Guid("10000000-0000-0000-0000-000000000001"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000021"), "Officer B1", "officer.b1@example.test", new Guid("10000000-0000-0000-0000-000000000002"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000031"), "Officer C1", "officer.c1@example.test", new Guid("10000000-0000-0000-0000-000000000003"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000041"), "Officer D1", "officer.d1@example.test", new Guid("10000000-0000-0000-0000-000000000004"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000051"), "Officer E1", "officer.e1@example.test", new Guid("10000000-0000-0000-0000-000000000005"), "Officer" },
                    { new Guid("20000000-0000-0000-0000-000000000061"), "Officer F1", "officer.f1@example.test", new Guid("10000000-0000-0000-0000-000000000006"), "Officer" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_claim_status_history_ActorUserId",
                schema: "claims",
                table: "claim_status_history",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_claim_status_history_ClaimId_OccurredAt",
                schema: "claims",
                table: "claim_status_history",
                columns: new[] { "ClaimId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_claims_AssignedOfficerId",
                schema: "claims",
                table: "claims",
                column: "AssignedOfficerId");

            migrationBuilder.CreateIndex(
                name: "IX_claims_MarketId",
                schema: "claims",
                table: "claims",
                column: "MarketId");

            migrationBuilder.CreateIndex(
                name: "IX_claims_Number",
                schema: "claims",
                table: "claims",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_claims_claimant_idempotency_key",
                schema: "claims",
                table: "claims",
                columns: new[] { "ClaimantId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_markets_Code",
                schema: "claims",
                table: "markets",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_MarketId",
                schema: "identity",
                table: "users",
                column: "MarketId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "claim_status_history",
                schema: "claims");

            migrationBuilder.DropTable(
                name: "claims",
                schema: "claims");

            migrationBuilder.DropTable(
                name: "users",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "markets",
                schema: "claims");

            migrationBuilder.DropSequence(
                name: "claim_number_seq",
                schema: "claims");
        }
    }
}
