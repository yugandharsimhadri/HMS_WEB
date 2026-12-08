using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class CaseProceduresDoctorTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TokenCode",
                table: "Visits",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TokenPrefix",
                table: "Doctors",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DentalCaseProcedures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DentalCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    ProcedureId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProcedureName = table.Column<string>(type: "text", nullable: false),
                    Teeth = table.Column<string>(type: "text", nullable: true),
                    Price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "bytea", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DentalCaseProcedures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DentalCaseProcedures_DentalCases_DentalCaseId",
                        column: x => x.DentalCaseId,
                        principalTable: "DentalCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DentalCaseProcedures_Procedures_ProcedureId",
                        column: x => x.ProcedureId,
                        principalTable: "Procedures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DentalCaseProcedures_DentalCaseId",
                table: "DentalCaseProcedures",
                column: "DentalCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalCaseProcedures_ProcedureId",
                table: "DentalCaseProcedures",
                column: "ProcedureId");

            // Tokens handed out before tokens carried the doctor's prefix keep their number as it was.
            migrationBuilder.Sql("""UPDATE "Visits" SET "TokenCode" = "TokenNo"::text WHERE "TokenCode" = '';""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DentalCaseProcedures");

            migrationBuilder.DropColumn(
                name: "TokenCode",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "TokenPrefix",
                table: "Doctors");
        }
    }
}
