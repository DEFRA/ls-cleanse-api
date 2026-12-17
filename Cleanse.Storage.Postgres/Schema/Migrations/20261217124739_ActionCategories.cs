using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cleanse.Storage.Postgres.Schema.Migrations
{
    /// <inheritdoc />
    public partial class ActionCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_coded_values_list_name",
                table: "coded_values");

            migrationBuilder.DropCheckConstraint(
                name: "ck_coded_values_list",
                table: "coded_values");

            migrationBuilder.AddColumn<Guid>(
                name: "category_id",
                table: "coded_values",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_coded_values_category_id",
                table: "coded_values",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ux_coded_values_list_category_name",
                table: "coded_values",
                columns: new[] { "list", "category_id", "name_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_coded_values_list_name",
                table: "coded_values",
                columns: new[] { "list", "name_key" },
                unique: true,
                filter: "category_id IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_coded_values_list",
                table: "coded_values",
                sql: "list IN ('action-types', 'resolved-reasons', 'cant-resolve-reasons', 'action-categories')");

            migrationBuilder.AddForeignKey(
                name: "fk_coded_values_category",
                table: "coded_values",
                column: "category_id",
                principalTable: "coded_values",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_coded_values_category",
                table: "coded_values");

            migrationBuilder.DropIndex(
                name: "IX_coded_values_category_id",
                table: "coded_values");

            migrationBuilder.DropIndex(
                name: "ux_coded_values_list_category_name",
                table: "coded_values");

            migrationBuilder.DropIndex(
                name: "ux_coded_values_list_name",
                table: "coded_values");

            migrationBuilder.DropCheckConstraint(
                name: "ck_coded_values_list",
                table: "coded_values");

            migrationBuilder.DropColumn(
                name: "category_id",
                table: "coded_values");

            migrationBuilder.CreateIndex(
                name: "ux_coded_values_list_name",
                table: "coded_values",
                columns: new[] { "list", "name_key" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_coded_values_list",
                table: "coded_values",
                sql: "list IN ('action-types', 'resolved-reasons', 'cant-resolve-reasons')");
        }
    }
}
