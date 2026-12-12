using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <summary>
    /// Supplier import formats become a shared master: one set for every clinic (TenantId =
    /// no clinic) instead of a copy in each. Data only - the table is unchanged.
    ///
    /// Clinics could never edit their copies (there was no screen for it), so every copy of a
    /// name is the same seed: the oldest becomes the shared row and the copies go. Nothing
    /// points at a profile by id (a stock entry keeps the format's name), so removing the
    /// copies orphans nothing. See docs/SHARED_MASTERS.md.
    /// </summary>
    public partial class SharedImportProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "ImportProfiles" ("Id", "TenantId", "Name", "Description", "ColumnMap", "DateFormats",
                                              "ExpiryFormats", "DefaultGstRate", "IsActive", "RowVersion", "CreatedAt", "IsDeleted")
                SELECT DISTINCT ON (p."Name")
                       gen_random_uuid(), '00000000-0000-0000-0000-000000000000', p."Name", p."Description", p."ColumnMap",
                       p."DateFormats", p."ExpiryFormats", p."DefaultGstRate", p."IsActive", p."RowVersion", now(), FALSE
                FROM "ImportProfiles" p
                WHERE p."TenantId" <> '00000000-0000-0000-0000-000000000000' AND NOT p."IsDeleted"
                  AND NOT EXISTS (SELECT 1 FROM "ImportProfiles" s
                                  WHERE s."TenantId" = '00000000-0000-0000-0000-000000000000' AND s."Name" = p."Name")
                ORDER BY p."Name", p."CreatedAt";

                DELETE FROM "ImportProfiles" p
                WHERE p."TenantId" <> '00000000-0000-0000-0000-000000000000'
                  AND EXISTS (SELECT 1 FROM "ImportProfiles" s
                              WHERE s."TenantId" = '00000000-0000-0000-0000-000000000000' AND s."Name" = p."Name");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to a copy in every clinic.
            migrationBuilder.Sql("""
                INSERT INTO "ImportProfiles" ("Id", "TenantId", "Name", "Description", "ColumnMap", "DateFormats",
                                              "ExpiryFormats", "DefaultGstRate", "IsActive", "RowVersion", "CreatedAt", "IsDeleted")
                SELECT gen_random_uuid(), t."Id", s."Name", s."Description", s."ColumnMap", s."DateFormats",
                       s."ExpiryFormats", s."DefaultGstRate", s."IsActive", s."RowVersion", now(), FALSE
                FROM "ImportProfiles" s
                CROSS JOIN "Tenants" t
                WHERE s."TenantId" = '00000000-0000-0000-0000-000000000000' AND NOT s."IsDeleted"
                  AND NOT EXISTS (SELECT 1 FROM "ImportProfiles" c WHERE c."TenantId" = t."Id" AND c."Name" = s."Name");

                DELETE FROM "ImportProfiles" WHERE "TenantId" = '00000000-0000-0000-0000-000000000000';
                """);
        }
    }
}
