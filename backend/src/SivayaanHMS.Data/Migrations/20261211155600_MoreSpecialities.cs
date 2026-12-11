using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <summary>
    /// Gives every clinic the rest of the specialities (Anesthesiology to Urology) now in
    /// SpecialityCodes.BuiltIn. Data only - no table changes. A clinic that already has the
    /// code, or a speciality of that name of its own (say "Psychiatry"), is left as it is;
    /// the new ones go after everything the clinic has, A-Z, so its own order is kept.
    /// </summary>
    public partial class MoreSpecialities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "DoctorSpecialities"
                    ("Id", "TenantId", "Code", "Name", "IsSystem", "Active", "SortOrder", "RowVersion", "CreatedAt", "IsDeleted")
                SELECT gen_random_uuid(), t."TenantId", v.code, v.name, TRUE, TRUE,
                       COALESCE((SELECT MAX(s."SortOrder") FROM "DoctorSpecialities" s WHERE s."TenantId" = t."TenantId"), 0) + 10 * v.n,
                       decode(md5(random()::text), 'hex'), now(), FALSE
                FROM (SELECT "Id" AS "TenantId" FROM "Tenants" UNION SELECT DISTINCT "TenantId" FROM "DoctorSpecialities") t
                CROSS JOIN (VALUES
                    ('anesthesiology', 'Anesthesiology', 1),
                    ('audiology', 'Audiology & Speech Therapy', 2),
                    ('ayurveda', 'Ayurveda', 3),
                    ('cardiothoracic-surgery', 'Cardiothoracic & Vascular Surgery', 4),
                    ('clinical-psychology', 'Clinical Psychology', 5),
                    ('critical-care', 'Critical Care Medicine', 6),
                    ('diabetology', 'Diabetology', 7),
                    ('dietetics', 'Dietetics & Nutrition', 8),
                    ('emergency-medicine', 'Emergency Medicine', 9),
                    ('endocrinology', 'Endocrinology', 10),
                    ('endodontics', 'Endodontics', 11),
                    ('family-medicine', 'Family Medicine', 12),
                    ('gastroenterology', 'Gastroenterology', 13),
                    ('geriatrics', 'Geriatrics', 14),
                    ('hematology', 'Hematology', 15),
                    ('hepatology', 'Hepatology', 16),
                    ('homeopathy', 'Homeopathy', 17),
                    ('infectious-diseases', 'Infectious Diseases', 18),
                    ('internal-medicine', 'Internal Medicine', 19),
                    ('medical-oncology', 'Medical Oncology', 20),
                    ('neonatology', 'Neonatology', 21),
                    ('nephrology', 'Nephrology', 22),
                    ('neurosurgery', 'Neurosurgery', 23),
                    ('nuclear-medicine', 'Nuclear Medicine', 24),
                    ('optometry', 'Optometry', 25),
                    ('oral-maxillofacial-surgery', 'Oral & Maxillofacial Surgery', 26),
                    ('orthodontics', 'Orthodontics', 27),
                    ('pain-medicine', 'Pain Medicine', 28),
                    ('pathology', 'Pathology', 29),
                    ('pediatric-dentistry', 'Pediatric Dentistry', 30),
                    ('pediatric-surgery', 'Pediatric Surgery', 31),
                    ('periodontics', 'Periodontics', 32),
                    ('physical-medicine', 'Physical Medicine & Rehabilitation', 33),
                    ('plastic-surgery', 'Plastic & Reconstructive Surgery', 34),
                    ('prosthodontics', 'Prosthodontics', 35),
                    ('psychiatry', 'Psychiatry', 36),
                    ('pulmonology', 'Pulmonology', 37),
                    ('radiation-oncology', 'Radiation Oncology', 38),
                    ('radiology', 'Radiology', 39),
                    ('reproductive-medicine', 'Reproductive Medicine & IVF', 40),
                    ('rheumatology', 'Rheumatology', 41),
                    ('sports-medicine', 'Sports Medicine', 42),
                    ('surgical-gastroenterology', 'Surgical Gastroenterology', 43),
                    ('surgical-oncology', 'Surgical Oncology', 44),
                    ('urology', 'Urology', 45)
                ) AS v(code, name, n)
                WHERE NOT EXISTS (
                    SELECT 1 FROM "DoctorSpecialities" s
                    WHERE s."TenantId" = t."TenantId" AND (s."Code" = v.code OR lower(trim(s."Name")) = lower(v.name)))
                ON CONFLICT ("TenantId", "Code") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only the ones no doctor has been given.
            migrationBuilder.Sql("""
                DELETE FROM "DoctorSpecialities" s
                WHERE s."IsSystem" AND s."Code" IN ('anesthesiology', 'audiology', 'ayurveda', 'cardiothoracic-surgery', 'clinical-psychology', 'critical-care', 'diabetology', 'dietetics', 'emergency-medicine', 'endocrinology', 'endodontics', 'family-medicine', 'gastroenterology', 'geriatrics', 'hematology', 'hepatology', 'homeopathy', 'infectious-diseases', 'internal-medicine', 'medical-oncology', 'neonatology', 'nephrology', 'neurosurgery', 'nuclear-medicine', 'optometry', 'oral-maxillofacial-surgery', 'orthodontics', 'pain-medicine', 'pathology', 'pediatric-dentistry', 'pediatric-surgery', 'periodontics', 'physical-medicine', 'plastic-surgery', 'prosthodontics', 'psychiatry', 'pulmonology', 'radiation-oncology', 'radiology', 'reproductive-medicine', 'rheumatology', 'sports-medicine', 'surgical-gastroenterology', 'surgical-oncology', 'urology')
                  AND NOT EXISTS (SELECT 1 FROM "DoctorSpecialityAssignments" a WHERE a."SpecialityId" = s."Id")
                  AND NOT EXISTS (SELECT 1 FROM "Doctors" d WHERE d."SpecialityId" = s."Id");
                """);
        }
    }
}
