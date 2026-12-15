using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FareLang.Migrations
{
    /// <inheritdoc />
    public partial class RecordFarePublications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FarePublications",
                schema: "farelang",
                columns: table => new
                {
                    VersionId = table.Column<int>(type: "integer", nullable: false),
                    PublishedBy = table.Column<string>(type: "text", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FarePublications", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_FarePublications_FareMatrixVersions_VersionId",
                        column: x => x.VersionId,
                        principalSchema: "farelang",
                        principalTable: "FareMatrixVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FarePublications",
                schema: "farelang");
        }
    }
}
