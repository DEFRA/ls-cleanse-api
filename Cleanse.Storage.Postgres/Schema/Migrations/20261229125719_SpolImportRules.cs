using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cleanse.Storage.Postgres.Schema.Migrations
{
    /// <inheritdoc />
    public partial class SpolImportRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "activity_from_utc",
                table: "mi_refresh",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "spol_exclusive",
                table: "issues",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "actions_recorded",
                table: "import_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "closed_unmatched",
                table: "import_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "issues_created",
                table: "import_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "locked",
                table: "import_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "no_longer_found",
                table: "import_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "assisted_digital",
                table: "holdings",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "spol_locked_at_utc",
                table: "holdings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "credited_user_id",
                table: "holding_actions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "credited_user_name",
                table: "holding_actions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "holding_actions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "activity_from_utc",
                table: "mi_refresh");

            migrationBuilder.DropColumn(
                name: "spol_exclusive",
                table: "issues");

            migrationBuilder.DropColumn(
                name: "actions_recorded",
                table: "import_jobs");

            migrationBuilder.DropColumn(
                name: "closed_unmatched",
                table: "import_jobs");

            migrationBuilder.DropColumn(
                name: "issues_created",
                table: "import_jobs");

            migrationBuilder.DropColumn(
                name: "locked",
                table: "import_jobs");

            migrationBuilder.DropColumn(
                name: "no_longer_found",
                table: "import_jobs");

            migrationBuilder.DropColumn(
                name: "assisted_digital",
                table: "holdings");

            migrationBuilder.DropColumn(
                name: "spol_locked_at_utc",
                table: "holdings");

            migrationBuilder.DropColumn(
                name: "credited_user_id",
                table: "holding_actions");

            migrationBuilder.DropColumn(
                name: "credited_user_name",
                table: "holding_actions");

            migrationBuilder.DropColumn(
                name: "source",
                table: "holding_actions");
        }
    }
}
