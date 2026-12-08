using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsPlatform.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClaimRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // xmin is a Postgres system column that already exists on every table.
            // This migration only records the row-version mapping in the model snapshot.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: see Up.
        }
    }
}
