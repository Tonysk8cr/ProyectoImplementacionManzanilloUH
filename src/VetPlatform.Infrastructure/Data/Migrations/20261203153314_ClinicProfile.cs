using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VetPlatform.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClinicProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Clinics",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Clinics",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "ClinicOpeningHours",
                columns: table => new
                {
                    ClinicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Day = table.Column<int>(type: "int", nullable: false),
                    Opens = table.Column<TimeOnly>(type: "time", nullable: false),
                    Closes = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClinicOpeningHours", x => new { x.ClinicId, x.Day });
                    table.ForeignKey(
                        name: "FK_ClinicOpeningHours_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ClinicServiceOfferings",
                columns: table => new
                {
                    ClinicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Service = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClinicServiceOfferings", x => new { x.ClinicId, x.Service });
                    table.ForeignKey(
                        name: "FK_ClinicServiceOfferings_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clinics_SearchText",
                table: "Clinics",
                column: "SearchText");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicServiceOfferings_Service_ClinicId",
                table: "ClinicServiceOfferings",
                columns: new[] { "Service", "ClinicId" });

            // Relleno de clínicas existentes (Somee). Equivale a TextNormalizer para tildes del español;
            // EF recalcula SearchText en cuanto la clínica se vuelve a guardar.
            migrationBuilder.Sql(
                "UPDATE Clinics SET SearchText = LEFT(LTRIM(RTRIM(REPLACE(TRANSLATE(LOWER(Name + N' ' + Address), " +
                "N'áéíóúüñàèìòù', N'aeiouunaeiou'), N'  ', N' '))), 400);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClinicOpeningHours");

            migrationBuilder.DropTable(
                name: "ClinicServiceOfferings");

            migrationBuilder.DropIndex(
                name: "IX_Clinics_SearchText",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Clinics");

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Clinics");
        }
    }
}
