using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScaleIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Visits_FeePaidOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Visits_FollowUpOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Visits_ScheduledOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_VaccineMasters_Name",
                table: "VaccineMasters");

            migrationBuilder.DropIndex(
                name: "IX_StockEntries_SupplierInvoiceNo",
                table: "StockEntries");

            migrationBuilder.DropIndex(
                name: "IX_StockAdjustments_AdjustedOn",
                table: "StockAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_Sales_BillDate",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_RoomTypes_Name",
                table: "RoomTypes");

            migrationBuilder.DropIndex(
                name: "IX_ReminderLogs_DueOn",
                table: "ReminderLogs");

            migrationBuilder.DropIndex(
                name: "IX_Products_Name",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Procedures_Department_Name",
                table: "Procedures");

            migrationBuilder.DropIndex(
                name: "IX_ProcedureBills_BillDate",
                table: "ProcedureBills");

            migrationBuilder.DropIndex(
                name: "IX_Patients_Name",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_Phone",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_LabReports_Name",
                table: "LabReports");

            migrationBuilder.DropIndex(
                name: "IX_LabPackageMasters_Name",
                table: "LabPackageMasters");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_OrderDate",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_LabAnalytes_Name",
                table: "LabAnalytes");

            migrationBuilder.DropIndex(
                name: "IX_IpServices_Name",
                table: "IpServices");

            migrationBuilder.DropIndex(
                name: "IX_IpPayments_PaidOn",
                table: "IpPayments");

            migrationBuilder.DropIndex(
                name: "IX_IpCharges_ChargeDate",
                table: "IpCharges");

            migrationBuilder.DropIndex(
                name: "IX_IpBills_BilledOn",
                table: "IpBills");

            migrationBuilder.DropIndex(
                name: "IX_HealthPackages_Name",
                table: "HealthPackages");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticTests_Name",
                table: "DiagnosticTests");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticBills_BillDate",
                table: "DiagnosticBills");

            migrationBuilder.DropIndex(
                name: "IX_DentalReplacementMasters_Name",
                table: "DentalReplacementMasters");

            migrationBuilder.DropIndex(
                name: "IX_DentalPayments_PaidOn",
                table: "DentalPayments");

            migrationBuilder.DropIndex(
                name: "IX_DentalPackageMasters_Name",
                table: "DentalPackageMasters");

            migrationBuilder.DropIndex(
                name: "IX_DentalLabWorks_Status",
                table: "DentalLabWorks");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_At",
                table: "AuditLog");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_ScheduledOn",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_AntenatalVisits_VisitedOn",
                table: "AntenatalVisits");

            migrationBuilder.DropIndex(
                name: "IX_AnesthesiaTypeMasters_Name",
                table: "AnesthesiaTypeMasters");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_AdmittedOn",
                table: "Admissions");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_DischargedOn",
                table: "Admissions");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_Status",
                table: "Admissions");

            migrationBuilder.AddColumn<string>(
                name: "PhoneDigitsReversed",
                table: "Patients",
                type: "text",
                nullable: false,
                computedColumnSql: "reverse(regexp_replace(\"Phone\", '[^0-9]', '', 'g'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Visits_TenantId_FeePaidOn",
                table: "Visits",
                columns: new[] { "TenantId", "FeePaidOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_TenantId_FollowUpOn",
                table: "Visits",
                columns: new[] { "TenantId", "FollowUpOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Visits_TenantId_ScheduledOn",
                table: "Visits",
                columns: new[] { "TenantId", "ScheduledOn" });

            migrationBuilder.CreateIndex(
                name: "IX_VaccineMasters_TenantId_Name",
                table: "VaccineMasters",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_StockEntries_TenantId_SupplierInvoiceNo",
                table: "StockEntries",
                columns: new[] { "TenantId", "SupplierInvoiceNo" });

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_TenantId_AdjustedOn",
                table: "StockAdjustments",
                columns: new[] { "TenantId", "AdjustedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_TenantId_BillDate",
                table: "Sales",
                columns: new[] { "TenantId", "BillDate" });

            migrationBuilder.CreateIndex(
                name: "IX_RoomTypes_TenantId_Name",
                table: "RoomTypes",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ReminderLogs_TenantId_DueOn",
                table: "ReminderLogs",
                columns: new[] { "TenantId", "DueOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Name",
                table: "Products",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_TenantId_Department_Name",
                table: "Procedures",
                columns: new[] { "TenantId", "Department", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureBills_TenantId_BillDate",
                table: "ProcedureBills",
                columns: new[] { "TenantId", "BillDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_CreatedAt",
                table: "Patients",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_Name",
                table: "Patients",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_Phone",
                table: "Patients",
                columns: new[] { "TenantId", "Phone" });

            migrationBuilder.CreateIndex(
                name: "IX_Patients_TenantId_PhoneDigitsReversed",
                table: "Patients",
                columns: new[] { "TenantId", "PhoneDigitsReversed" })
                .Annotation("Npgsql:IndexOperators", new[] { null, "text_pattern_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_LabReports_TenantId_Name",
                table: "LabReports",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_LabPackageMasters_TenantId_Name",
                table: "LabPackageMasters",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_TenantId_OrderDate",
                table: "LabOrders",
                columns: new[] { "TenantId", "OrderDate" });

            migrationBuilder.CreateIndex(
                name: "IX_LabAnalytes_TenantId_Name",
                table: "LabAnalytes",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_IpServices_TenantId_Name",
                table: "IpServices",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_IpPayments_TenantId_PaidOn",
                table: "IpPayments",
                columns: new[] { "TenantId", "PaidOn" });

            migrationBuilder.CreateIndex(
                name: "IX_IpCharges_TenantId_ChargeDate",
                table: "IpCharges",
                columns: new[] { "TenantId", "ChargeDate" });

            migrationBuilder.CreateIndex(
                name: "IX_IpBills_TenantId_BilledOn",
                table: "IpBills",
                columns: new[] { "TenantId", "BilledOn" });

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackages_TenantId_Name",
                table: "HealthPackages",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticTests_TenantId_Name",
                table: "DiagnosticTests",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBills_TenantId_BillDate",
                table: "DiagnosticBills",
                columns: new[] { "TenantId", "BillDate" });

            migrationBuilder.CreateIndex(
                name: "IX_DentalReplacementMasters_TenantId_Name",
                table: "DentalReplacementMasters",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_DentalPayments_TenantId_PaidOn",
                table: "DentalPayments",
                columns: new[] { "TenantId", "PaidOn" });

            migrationBuilder.CreateIndex(
                name: "IX_DentalPackageMasters_TenantId_Name",
                table: "DentalPackageMasters",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_DentalLabWorks_TenantId_Status",
                table: "DentalLabWorks",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_TenantId_At",
                table: "AuditLog",
                columns: new[] { "TenantId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_ScheduledOn",
                table: "Appointments",
                columns: new[] { "TenantId", "ScheduledOn" });

            migrationBuilder.CreateIndex(
                name: "IX_AntenatalVisits_TenantId_VisitedOn",
                table: "AntenatalVisits",
                columns: new[] { "TenantId", "VisitedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_AnesthesiaTypeMasters_TenantId_Name",
                table: "AnesthesiaTypeMasters",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_TenantId_AdmittedOn",
                table: "Admissions",
                columns: new[] { "TenantId", "AdmittedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_TenantId_DischargedOn",
                table: "Admissions",
                columns: new[] { "TenantId", "DischargedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_TenantId_Status",
                table: "Admissions",
                columns: new[] { "TenantId", "Status" });

            // "Anywhere in the text" search (LIKE '%term%') - patients by name, phone or
            // number, medicines by name, generic, maker, strength or rack - cannot use an
            // ordinary index, so every search read the clinic's whole table. Trigram
            // (pg_trgm) indexes answer it, led by the clinic (btree_gin) so a common word
            // is looked up in one clinic's rows, not in every clinic's and then filtered.
            // EF cannot model them; they live here.
            //
            // Both are "trusted" extensions (PostgreSQL 13+): the database owner may create
            // them. Where one cannot be created the migration still succeeds: without
            // btree_gin the indexes cover every clinic together (slower with many clinics);
            // without pg_trgm there are none and search reads the table, as before. A
            // superuser can then create the extension and re-run this block by hand
            // (docs/PERFORMANCE.md).
            migrationBuilder.Sql("""
                DO $trgm$
                DECLARE
                    target text[];
                    lead text := '';
                BEGIN
                    BEGIN
                        CREATE EXTENSION IF NOT EXISTS pg_trgm;
                    EXCEPTION WHEN OTHERS THEN
                        RAISE NOTICE 'pg_trgm could not be created (%): search indexes skipped', SQLERRM;
                    END;
                    BEGIN
                        CREATE EXTENSION IF NOT EXISTS btree_gin;
                    EXCEPTION WHEN OTHERS THEN
                        RAISE NOTICE 'btree_gin could not be created (%): search indexes cover all clinics together', SQLERRM;
                    END;
                    IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'btree_gin') THEN
                        lead := '"TenantId", ';
                    END IF;
                    IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_trgm') THEN
                        FOREACH target SLICE 1 IN ARRAY ARRAY[
                            ['Patients', 'Name'], ['Patients', 'Phone'], ['Patients', 'PatientNo'],
                            ['Products', 'Name'], ['Products', 'GenericName'], ['Products', 'Manufacturer'],
                            ['Products', 'Strength'], ['Products', 'RackLocation']]
                        LOOP
                            EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON %I USING gin (%s lower(%I) gin_trgm_ops)',
                                'IX_' || target[1] || '_' || target[2] || '_trgm', target[1], lead, target[2]);
                        END LOOP;
                    END IF;
                END
                $trgm$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS "IX_Patients_Name_trgm";
                DROP INDEX IF EXISTS "IX_Patients_Phone_trgm";
                DROP INDEX IF EXISTS "IX_Patients_PatientNo_trgm";
                DROP INDEX IF EXISTS "IX_Products_Name_trgm";
                DROP INDEX IF EXISTS "IX_Products_GenericName_trgm";
                DROP INDEX IF EXISTS "IX_Products_Manufacturer_trgm";
                DROP INDEX IF EXISTS "IX_Products_Strength_trgm";
                DROP INDEX IF EXISTS "IX_Products_RackLocation_trgm";
                """);

            migrationBuilder.DropIndex(
                name: "IX_Visits_TenantId_FeePaidOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Visits_TenantId_FollowUpOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_Visits_TenantId_ScheduledOn",
                table: "Visits");

            migrationBuilder.DropIndex(
                name: "IX_VaccineMasters_TenantId_Name",
                table: "VaccineMasters");

            migrationBuilder.DropIndex(
                name: "IX_StockEntries_TenantId_SupplierInvoiceNo",
                table: "StockEntries");

            migrationBuilder.DropIndex(
                name: "IX_StockAdjustments_TenantId_AdjustedOn",
                table: "StockAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_Sales_TenantId_BillDate",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_RoomTypes_TenantId_Name",
                table: "RoomTypes");

            migrationBuilder.DropIndex(
                name: "IX_ReminderLogs_TenantId_DueOn",
                table: "ReminderLogs");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Name",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Procedures_TenantId_Department_Name",
                table: "Procedures");

            migrationBuilder.DropIndex(
                name: "IX_ProcedureBills_TenantId_BillDate",
                table: "ProcedureBills");

            migrationBuilder.DropIndex(
                name: "IX_Patients_TenantId_CreatedAt",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_TenantId_Name",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_TenantId_Phone",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_TenantId_PhoneDigitsReversed",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_LabReports_TenantId_Name",
                table: "LabReports");

            migrationBuilder.DropIndex(
                name: "IX_LabPackageMasters_TenantId_Name",
                table: "LabPackageMasters");

            migrationBuilder.DropIndex(
                name: "IX_LabOrders_TenantId_OrderDate",
                table: "LabOrders");

            migrationBuilder.DropIndex(
                name: "IX_LabAnalytes_TenantId_Name",
                table: "LabAnalytes");

            migrationBuilder.DropIndex(
                name: "IX_IpServices_TenantId_Name",
                table: "IpServices");

            migrationBuilder.DropIndex(
                name: "IX_IpPayments_TenantId_PaidOn",
                table: "IpPayments");

            migrationBuilder.DropIndex(
                name: "IX_IpCharges_TenantId_ChargeDate",
                table: "IpCharges");

            migrationBuilder.DropIndex(
                name: "IX_IpBills_TenantId_BilledOn",
                table: "IpBills");

            migrationBuilder.DropIndex(
                name: "IX_HealthPackages_TenantId_Name",
                table: "HealthPackages");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticTests_TenantId_Name",
                table: "DiagnosticTests");

            migrationBuilder.DropIndex(
                name: "IX_DiagnosticBills_TenantId_BillDate",
                table: "DiagnosticBills");

            migrationBuilder.DropIndex(
                name: "IX_DentalReplacementMasters_TenantId_Name",
                table: "DentalReplacementMasters");

            migrationBuilder.DropIndex(
                name: "IX_DentalPayments_TenantId_PaidOn",
                table: "DentalPayments");

            migrationBuilder.DropIndex(
                name: "IX_DentalPackageMasters_TenantId_Name",
                table: "DentalPackageMasters");

            migrationBuilder.DropIndex(
                name: "IX_DentalLabWorks_TenantId_Status",
                table: "DentalLabWorks");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_TenantId_At",
                table: "AuditLog");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_TenantId_ScheduledOn",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_AntenatalVisits_TenantId_VisitedOn",
                table: "AntenatalVisits");

            migrationBuilder.DropIndex(
                name: "IX_AnesthesiaTypeMasters_TenantId_Name",
                table: "AnesthesiaTypeMasters");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_TenantId_AdmittedOn",
                table: "Admissions");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_TenantId_DischargedOn",
                table: "Admissions");

            migrationBuilder.DropIndex(
                name: "IX_Admissions_TenantId_Status",
                table: "Admissions");

            migrationBuilder.DropColumn(
                name: "PhoneDigitsReversed",
                table: "Patients");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_FeePaidOn",
                table: "Visits",
                column: "FeePaidOn");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_FollowUpOn",
                table: "Visits",
                column: "FollowUpOn");

            migrationBuilder.CreateIndex(
                name: "IX_Visits_ScheduledOn",
                table: "Visits",
                column: "ScheduledOn");

            migrationBuilder.CreateIndex(
                name: "IX_VaccineMasters_Name",
                table: "VaccineMasters",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_StockEntries_SupplierInvoiceNo",
                table: "StockEntries",
                column: "SupplierInvoiceNo");

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_AdjustedOn",
                table: "StockAdjustments",
                column: "AdjustedOn");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_BillDate",
                table: "Sales",
                column: "BillDate");

            migrationBuilder.CreateIndex(
                name: "IX_RoomTypes_Name",
                table: "RoomTypes",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_ReminderLogs_DueOn",
                table: "ReminderLogs",
                column: "DueOn");

            migrationBuilder.CreateIndex(
                name: "IX_Products_Name",
                table: "Products",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Procedures_Department_Name",
                table: "Procedures",
                columns: new[] { "Department", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureBills_BillDate",
                table: "ProcedureBills",
                column: "BillDate");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_Name",
                table: "Patients",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_Phone",
                table: "Patients",
                column: "Phone");

            migrationBuilder.CreateIndex(
                name: "IX_LabReports_Name",
                table: "LabReports",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_LabPackageMasters_Name",
                table: "LabPackageMasters",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_LabOrders_OrderDate",
                table: "LabOrders",
                column: "OrderDate");

            migrationBuilder.CreateIndex(
                name: "IX_LabAnalytes_Name",
                table: "LabAnalytes",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_IpServices_Name",
                table: "IpServices",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_IpPayments_PaidOn",
                table: "IpPayments",
                column: "PaidOn");

            migrationBuilder.CreateIndex(
                name: "IX_IpCharges_ChargeDate",
                table: "IpCharges",
                column: "ChargeDate");

            migrationBuilder.CreateIndex(
                name: "IX_IpBills_BilledOn",
                table: "IpBills",
                column: "BilledOn");

            migrationBuilder.CreateIndex(
                name: "IX_HealthPackages_Name",
                table: "HealthPackages",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticTests_Name",
                table: "DiagnosticTests",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBills_BillDate",
                table: "DiagnosticBills",
                column: "BillDate");

            migrationBuilder.CreateIndex(
                name: "IX_DentalReplacementMasters_Name",
                table: "DentalReplacementMasters",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_DentalPayments_PaidOn",
                table: "DentalPayments",
                column: "PaidOn");

            migrationBuilder.CreateIndex(
                name: "IX_DentalPackageMasters_Name",
                table: "DentalPackageMasters",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_DentalLabWorks_Status",
                table: "DentalLabWorks",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_At",
                table: "AuditLog",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_ScheduledOn",
                table: "Appointments",
                column: "ScheduledOn");

            migrationBuilder.CreateIndex(
                name: "IX_AntenatalVisits_VisitedOn",
                table: "AntenatalVisits",
                column: "VisitedOn");

            migrationBuilder.CreateIndex(
                name: "IX_AnesthesiaTypeMasters_Name",
                table: "AnesthesiaTypeMasters",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_AdmittedOn",
                table: "Admissions",
                column: "AdmittedOn");

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_DischargedOn",
                table: "Admissions",
                column: "DischargedOn");

            migrationBuilder.CreateIndex(
                name: "IX_Admissions_Status",
                table: "Admissions",
                column: "Status");
        }
    }
}
