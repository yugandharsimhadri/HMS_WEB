using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class HealthPackagesAndWelcome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DiagnosticBills_PatientId",
                table: "DiagnosticBills");

            migrationBuilder.AddColumn<Guid>(
                name: "PackageBillId",
                table: "Visits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PackageDoctorId",
                table: "DiagnosticBills",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PackageId",
                table: "DiagnosticBills",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PackageIncludesConsultation",
                table: "DiagnosticBills",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PackageName",
                table: "DiagnosticBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PackagePrice",
                table: "DiagnosticBills",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "PackageValidUntil",
                table: "DiagnosticBills",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InPackage",
                table: "DiagnosticBillItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "WelcomeSentAt",
                table: "Appointments",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HealthPackages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    IncludesConsultation = table.Column<bool>(type: "boolean", nullable: false),
                    ConsultationDoctorId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValidDays = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_HealthPackages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HealthPackages_Doctors_ConsultationDoctorId",
                        column: x => x.ConsultationDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "HealthPackageTests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PackageId = table.Column<Guid>(type: "uuid", nullable: false),
                    TestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TestName = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("PK_HealthPackageTests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HealthPackageTests_DiagnosticTests_TestId",
                        column: x => x.TestId,
                        principalTable: "DiagnosticTests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HealthPackageTests_HealthPackages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "HealthPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_PackageBillId",
                table: "Visits",
                column: "PackageBillId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBills_PatientId_PackageId",
                table: "DiagnosticBills",
                columns: new[] { "PatientId", "PackageId" });

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackages_ConsultationDoctorId",
                table: "HealthPackages",
                column: "ConsultationDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackages_Name",
                table: "HealthPackages",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackageTests_PackageId",
                table: "HealthPackageTests",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackageTests_TestId",
                table: "HealthPackageTests",
                column: "TestId");

            migrationBuilder.AddForeignKey(
                name: "FK_Visits_DiagnosticBills_PackageBillId",
                table: "Visits",
                column: "PackageBillId",
                principalTable: "DiagnosticBills",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Visits_DiagnosticBills_PackageBillId",
                table: "Visits");

            migrationBuilder.DropTable(
                name: "HealthPackageTests");

            migrationBuilder.DropTable(
                name: "HealthPackages");

            migrationBuilder.DropIndex(
                name: "IX_Visits_PackageBillId",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticBills_PatientId_PackageId",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackageBillId",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "PackageDoctorId",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackageId",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackageIncludesConsultation",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackageName",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackagePrice",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "PackageValidUntil",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "InPackage",
                table: "DiagnosticBillItems");

            migrationBuilder.DropColumn(
                name: "WelcomeSentAt",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBills_PatientId",
                table: "DiagnosticBills",
                column: "PatientId");
        }
    }
}
