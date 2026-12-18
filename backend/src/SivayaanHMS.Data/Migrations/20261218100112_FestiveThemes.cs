using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class FestiveThemes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FestiveThemes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    StartsOn = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndsOn = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Greeting = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    GreetingLocal = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    EveryClinic = table.Column<bool>(type: "boolean", nullable: false),
                    ClinicIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FestiveThemes", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "FestiveThemes",
                columns: new[] { "Id", "ClinicIds", "EndsOn", "EveryClinic", "Greeting", "GreetingLocal", "IsOn", "Kind", "StartsOn", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { new Guid("6f1c2a52-6d4e-4b8e-9a51-0c1d2e3f4a01"), new Guid[0], new DateTime(2027, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), true, "Merry Christmas from {clinic}", null, false, "Christmas", new DateTime(2026, 12, 20, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null },
                    { new Guid("6f1c2a52-6d4e-4b8e-9a51-0c1d2e3f4a02"), new Guid[0], new DateTime(2027, 1, 17, 0, 0, 0, 0, DateTimeKind.Unspecified), true, "Happy Makara Sankranthi from {clinic}", "మకర సంక్రాంతి శుభాకాంక్షలు", false, "Sankranthi", new DateTime(2027, 1, 13, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_FestiveThemes_Kind",
                table: "FestiveThemes",
                column: "Kind",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FestiveThemes");
        }
    }
}
