using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FareLang.Migrations
{
    /// <inheritdoc />
    public partial class InitialFareMatrix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FareMatrixVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    VersionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false),
                    ChangeNote = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareMatrixVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FareRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FareMatrixVersionEntityId = table.Column<int>(type: "INTEGER", nullable: false),
                    JeepneyType = table.Column<int>(type: "INTEGER", nullable: false),
                    BaseFare = table.Column<decimal>(type: "TEXT", nullable: false),
                    RatePerKm = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FareRules_FareMatrixVersions_FareMatrixVersionEntityId",
                        column: x => x.FareMatrixVersionEntityId,
                        principalTable: "FareMatrixVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FareMatrixVersions_VersionNumber",
                table: "FareMatrixVersions",
                column: "VersionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FareRules_FareMatrixVersionEntityId_JeepneyType",
                table: "FareRules",
                columns: new[] { "FareMatrixVersionEntityId", "JeepneyType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FareRules");

            migrationBuilder.DropTable(
                name: "FareMatrixVersions");
        }
    }
}
