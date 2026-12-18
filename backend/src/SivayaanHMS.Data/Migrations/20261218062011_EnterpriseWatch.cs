using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnterpriseWatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnterpriseActivity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    BucketStart = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterpriseActivity", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EnterpriseIssues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    BucketStart = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Area = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterpriseIssues", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EnterprisePresence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    BucketStart = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LastAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Requests = table.Column<int>(type: "integer", nullable: false),
                    Device = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterprisePresence", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EnterpriseSignIns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    At = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Device = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterpriseSignIns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_TenantId_CreatedAt",
                table: "Visits",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VaccinationRecords_TenantId_CreatedAt",
                table: "VaccinationRecords",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_TenantId_CreatedAt",
                table: "Sales",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureBills_TenantId_CreatedAt",
                table: "ProcedureBills",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_TenantId_CreatedAt",
                table: "LabOrders",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBills_TenantId_CreatedAt",
                table: "DiagnosticBills",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DentalCases_TenantId_CreatedAt",
                table: "DentalCases",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_CreatedAt",
                table: "Appointments",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_TenantId_CreatedAt",
                table: "Admissions",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EnterpriseActivity_TenantId_BucketStart",
                table: "EnterpriseActivity",
                columns: new[] { "TenantId", "BucketStart" });

            migrationBuilder.CreateIndex(
                name: "IX_EnterpriseIssues_TenantId_BucketStart",
                table: "EnterpriseIssues",
                columns: new[] { "TenantId", "BucketStart" });

            migrationBuilder.CreateIndex(
                name: "IX_EnterpriseIssues_TenantId_UserId_BucketStart_Kind_Area",
                table: "EnterpriseIssues",
                columns: new[] { "TenantId", "UserId", "BucketStart", "Kind", "Area" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnterprisePresence_TenantId_BucketStart",
                table: "EnterprisePresence",
                columns: new[] { "TenantId", "BucketStart" });

            migrationBuilder.CreateIndex(
                name: "IX_EnterprisePresence_TenantId_UserId_BucketStart",
                table: "EnterprisePresence",
                columns: new[] { "TenantId", "UserId", "BucketStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnterpriseSignIns_TenantId_At",
                table: "EnterpriseSignIns",
                columns: new[] { "TenantId", "At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EnterpriseActivity");

            migrationBuilder.DropTable(
                name: "EnterpriseIssues");

            migrationBuilder.DropTable(
                name: "EnterprisePresence");

            migrationBuilder.DropTable(
                name: "EnterpriseSignIns");

            migrationBuilder.DropIndex(
                name: "IX_Visits_TenantId_CreatedAt",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_VaccinationRecords_TenantId_CreatedAt",
                table: "VaccinationRecords");

            migrationBuilder.DropIndex(
                name: "IX_Sales_TenantId_CreatedAt",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_ProcedureBills_TenantId_CreatedAt",
                table: "ProcedureBills");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_TenantId_CreatedAt",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticBills_TenantId_CreatedAt",
                table: "DiagnosticBills");

            migrationBuilder.DropIndex(
                name: "IX_DentalCases_TenantId_CreatedAt",
                table: "DentalCases");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_TenantId_CreatedAt",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_TenantId_CreatedAt",
                table: "Admissions");
        }
    }
}
