using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabPackageConsultation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PackageLabOrderId",
                table: "Visits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConsultationDoctorId",
                table: "LabPackageMasters",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IncludesConsultation",
                table: "LabPackageMasters",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ValidDays",
                table: "LabPackageMasters",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<Guid>(
                name: "PackageDoctorId",
                table: "LabOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PackageIncludesConsultation",
                table: "LabOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PackageName",
                table: "LabOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PackageValidUntil",
                table: "LabOrders",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Visits_PackageLabOrderId",
                table: "Visits",
                column: "PackageLabOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_Visits_LabOrders_PackageLabOrderId",
                table: "Visits",
                column: "PackageLabOrderId",
                principalTable: "LabOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Orders already sold as a package keep its name, for the receipt and the lab screen.
            migrationBuilder.Sql("""
                UPDATE "LabOrders" o SET "PackageName" = p."Name"
                FROM "LabPackageMasters" p
                WHERE o."PackageId" = p."Id" AND o."PackageName" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Visits_LabOrders_PackageLabOrderId",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Visits_PackageLabOrderId",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "PackageLabOrderId",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "ConsultationDoctorId",
                table: "LabPackageMasters");

            migrationBuilder.DropColumn(
                name: "IncludesConsultation",
                table: "LabPackageMasters");

            migrationBuilder.DropColumn(
                name: "ValidDays",
                table: "LabPackageMasters");

            migrationBuilder.DropColumn(
                name: "PackageDoctorId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "PackageIncludesConsultation",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "PackageName",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "PackageValidUntil",
                table: "LabOrders");
        }
    }
}
