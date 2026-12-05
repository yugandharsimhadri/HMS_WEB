using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class Concessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FeeConcession",
                table: "Visits",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FeeConcessionBy",
                table: "Visits",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FeeConcessionReason",
                table: "Visits",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "Sales",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionReason",
                table: "Sales",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "ProcedureBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionReason",
                table: "ProcedureBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Concession",
                table: "LabOrders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "LabOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionReason",
                table: "LabOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "IpBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "DiagnosticBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionReason",
                table: "DiagnosticBills",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Concession",
                table: "DentalCases",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionBy",
                table: "DentalCases",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConcessionReason",
                table: "DentalCases",
                type: "text",
                nullable: true);

            // On a lab order, Discount is now only a package's own discount. A discount on an
            // order without a package was a concession all along, so it moves across, marked
            // as given before limits existed. Totals do not change.
            migrationBuilder.Sql("""
                UPDATE "LabOrders"
                SET "Concession" = "Discount", "Discount" = 0,
                    "ConcessionReason" = 'Given before concession limits'
                WHERE "PackageId" IS NULL AND "Discount" > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeeConcession",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "FeeConcessionBy",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "FeeConcessionReason",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ConcessionReason",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "ProcedureBills");

            migrationBuilder.DropColumn(
                name: "ConcessionReason",
                table: "ProcedureBills");

            migrationBuilder.DropColumn(
                name: "Concession",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "ConcessionReason",
                table: "LabOrders");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "IpBills");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "ConcessionReason",
                table: "DiagnosticBills");

            migrationBuilder.DropColumn(
                name: "Concession",
                table: "DentalCases");

            migrationBuilder.DropColumn(
                name: "ConcessionBy",
                table: "DentalCases");

            migrationBuilder.DropColumn(
                name: "ConcessionReason",
                table: "DentalCases");
        }
    }
}
