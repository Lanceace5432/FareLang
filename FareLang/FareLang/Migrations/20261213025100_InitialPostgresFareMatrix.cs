using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FareLang.Migrations
{
    /// <inheritdoc />
    public partial class InitialPostgresFareMatrix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "farelang");

            migrationBuilder.CreateTable(
                name: "FareMatrixVersions",
                schema: "farelang",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    ChangeNote = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareMatrixVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FareRules",
                schema: "farelang",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FareMatrixVersionEntityId = table.Column<int>(type: "integer", nullable: false),
                    JeepneyType = table.Column<int>(type: "integer", nullable: false),
                    BaseFare = table.Column<decimal>(type: "numeric", nullable: false),
                    RatePerKm = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId",
                        column: x => x.FareMatrixVersionEntityId,
                        principalSchema: "farelang",
                        principalTable: "FareMatrixVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FareMatrixVersions_VersionNumber",
                schema: "farelang",
                table: "FareMatrixVersions",
                column: "VersionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FareRules_FareMatrixVersionEntityId_JeepneyType",
                schema: "farelang",
                table: "FareRules",
                columns: new[] { "FareMatrixVersionEntityId", "JeepneyType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FareRules",
                schema: "farelang");

            migrationBuilder.DropTable(
                name: "FareMatrixVersions",
                schema: "farelang");
        }
    }
}
