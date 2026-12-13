using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class DiagnosticsLabLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DiagnosticBillId",
                table: "LabOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiagnosticBillNo",
                table: "LabOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LabReportId",
                table: "DiagnosticTests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_DiagnosticBillId",
                table: "LabOrders",
                column: "DiagnosticBillId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticTests_LabReportId",
                table: "DiagnosticTests",
                column: "LabReportId");

            migrationBuilder.AddForeignKey(
                name: "FK_DiagnosticTests_LabReports_LabReportId",
                table: "DiagnosticTests",
                column: "LabReportId",
                principalTable: "LabReports",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_LabOrders_DiagnosticBills_DiagnosticBillId",
                table: "LabOrders",
                column: "DiagnosticBillId",
                principalTable: "DiagnosticBills",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DiagnosticTests_LabReports_LabReportId",
                table: "DiagnosticTests");

            migrationBuilder.DropForeignKey(
                name: "FK_LabOrders_DiagnosticBills_DiagnosticBillId",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_DiagnosticBillId",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticTests_LabReportId",
                table: "DiagnosticTests");

            migrationBuilder.DropColumn(
                name: "DiagnosticBillId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "DiagnosticBillNo",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "LabReportId",
                table: "DiagnosticTests");
        }
    }
}
