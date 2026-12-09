using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class DentalLabTests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DentalCaseId",
                table: "LabOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DentalChargeLineId",
                table: "LabOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestedByDoctorId",
                table: "LabOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResultsSeenOn",
                table: "LabOrders",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_DentalCaseId",
                table: "LabOrders",
                column: "DentalCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_RequestedByDoctorId",
                table: "LabOrders",
                column: "RequestedByDoctorId");

            migrationBuilder.AddForeignKey(
                name: "FK_LabOrders_DentalCases_DentalCaseId",
                table: "LabOrders",
                column: "DentalCaseId",
                principalTable: "DentalCases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LabOrders_Doctors_RequestedByDoctorId",
                table: "LabOrders",
                column: "RequestedByDoctorId",
                principalTable: "Doctors",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LabOrders_DentalCases_DentalCaseId",
                table: "LabOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_LabOrders_Doctors_RequestedByDoctorId",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_DentalCaseId",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_RequestedByDoctorId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "DentalCaseId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "DentalChargeLineId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "RequestedByDoctorId",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "ResultsSeenOn",
                table: "LabOrders");
        }
    }
}
