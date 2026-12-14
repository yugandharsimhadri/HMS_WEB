using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabReportDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "LabReports",
                type: "text",
                nullable: true);

            // Fill it in from the category every existing test already has, so
            // a clinic upgrading into this gets correct "DEPARTMENT OF ..."
            // headings without opening eighty-nine test masters. Only rows the
            // mapping recognises are touched; anything else is left null and
            // falls back to its category at print time.
            //
            // The mapping is LabDepartments.ForCategory, spelled out here
            // because a migration has to keep working when that code changes -
            // LabDepartmentsTests asserts the two agree.
            migrationBuilder.Sql("""
                UPDATE "LabReports" SET "Department" = CASE lower(btrim("Category"))
                    WHEN 'hematology'     THEN 'Hematology'
                    WHEN 'haematology'    THEN 'Hematology'
                    WHEN 'coagulation'    THEN 'Hematology'
                    WHEN 'biochemistry'   THEN 'Biochemistry'
                    WHEN 'electrolytes'   THEN 'Biochemistry'
                    WHEN 'cardiac'        THEN 'Biochemistry'
                    WHEN 'diabetes'       THEN 'Biochemistry'
                    WHEN 'thyroid'        THEN 'Immunology'
                    WHEN 'vitamins'       THEN 'Immunology'
                    WHEN 'tumour markers' THEN 'Immunology'
                    WHEN 'tumor markers'  THEN 'Immunology'
                    WHEN 'immunology'     THEN 'Immunology'
                    WHEN 'hormones'       THEN 'Hormones'
                    WHEN 'serology'       THEN 'Serology'
                    WHEN 'urine'          THEN 'Clinical Pathology'
                    WHEN 'stool'          THEN 'Clinical Pathology'
                    WHEN 'semen'          THEN 'Clinical Pathology'
                    WHEN 'clinical pathology' THEN 'Clinical Pathology'
                    WHEN 'microbiology'   THEN 'Microbiology'
                    WHEN 'culture'        THEN 'Microbiology'
                    WHEN 'histopathology' THEN 'Histopathology'
                    WHEN 'biopsy'         THEN 'Histopathology'
                    WHEN 'cytology'       THEN 'Cytology'
                    ELSE NULL
                END
                WHERE "Department" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Department",
                table: "LabReports");
        }
    }
}
