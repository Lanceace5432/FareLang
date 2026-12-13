using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FareLang.Migrations
{
    /// <inheritdoc />
    public partial class FareMatrixDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "farelang",
                table: "FareMatrixVersions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedBy",
                schema: "farelang",
                table: "FareMatrixVersions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Revision",
                schema: "farelang",
                table: "FareMatrixVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "farelang",
                table: "FareMatrixVersions",
                type: "timestamp with time zone",
                nullable: true);

            // Existing drafts need an edit token the first time they are opened.
            migrationBuilder.Sql("""
                UPDATE farelang."FareMatrixVersions"
                SET "Revision" = gen_random_uuid()
                WHERE "Status" = 0;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_FareMatrixVersions_Status",
                schema: "farelang",
                table: "FareMatrixVersions",
                column: "Status",
                unique: true,
                filter: "\"Status\" = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FareMatrixVersions_Status",
                schema: "farelang",
                table: "FareMatrixVersions");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "farelang",
                table: "FareMatrixVersions");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "farelang",
                table: "FareMatrixVersions");

            migrationBuilder.DropColumn(
                name: "Revision",
                schema: "farelang",
                table: "FareMatrixVersions");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "farelang",
                table: "FareMatrixVersions");
        }
    }
}
