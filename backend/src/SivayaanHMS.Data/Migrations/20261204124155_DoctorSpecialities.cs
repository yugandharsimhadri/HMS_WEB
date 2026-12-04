using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class DoctorSpecialities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SpecialityId",
                table: "Doctors",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DoctorSpecialities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_DoctorSpecialities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DoctorSpecialityAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DoctorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpecialityId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_DoctorSpecialityAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DoctorSpecialityAssignments_DoctorSpecialities_SpecialityId",
                        column: x => x.SpecialityId,
                        principalTable: "DoctorSpecialities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DoctorSpecialityAssignments_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Doctors_SpecialityId",
                table: "Doctors",
                column: "SpecialityId");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSpecialities_TenantId_Code",
                table: "DoctorSpecialities",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSpecialityAssignments_DoctorId_SpecialityId",
                table: "DoctorSpecialityAssignments",
                columns: new[] { "DoctorId", "SpecialityId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSpecialityAssignments_SpecialityId",
                table: "DoctorSpecialityAssignments",
                column: "SpecialityId");

            migrationBuilder.AddForeignKey(
                name: "FK_Doctors_DoctorSpecialities_SpecialityId",
                table: "Doctors",
                column: "SpecialityId",
                principalTable: "DoctorSpecialities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Every clinic already on file gets the built-in list (the same as
            // SpecialityCodes.BuiltIn, written out here so this migration never
            // changes), and every doctor already on file becomes General
            // Physician - their old free-text speciality is replaced - with the
            // link row that says so.
            migrationBuilder.Sql("""
                INSERT INTO "DoctorSpecialities"
                    ("Id", "TenantId", "Code", "Name", "IsSystem", "Active", "SortOrder", "RowVersion", "CreatedAt", "IsDeleted")
                SELECT gen_random_uuid(), t."TenantId", v.code, v.name, TRUE, TRUE, v.sort_order,
                       decode(md5(random()::text), 'hex'), now(), FALSE
                FROM (SELECT "Id" AS "TenantId" FROM "Tenants" UNION SELECT DISTINCT "TenantId" FROM "Doctors") t
                CROSS JOIN (VALUES
                    ('general-physician', 'General Physician', 10),
                    ('pediatrics', 'Pediatrics', 20),
                    ('gynecology', 'Gynecology & Obstetrics', 30),
                    ('dentistry', 'Dentistry', 40),
                    ('orthopedics', 'Orthopedics', 50),
                    ('dermatology', 'Dermatology', 60),
                    ('ent', 'ENT', 70),
                    ('ophthalmology', 'Ophthalmology', 80),
                    ('cardiology', 'Cardiology', 90),
                    ('general-surgery', 'General Surgery', 100),
                    ('neurology', 'Neurology', 110),
                    ('physiotherapy', 'Physiotherapy', 120)
                ) AS v(code, name, sort_order)
                ON CONFLICT ("TenantId", "Code") DO NOTHING;

                UPDATE "Doctors" d
                SET "SpecialityId" = s."Id", "Speciality" = s."Name"
                FROM "DoctorSpecialities" s
                WHERE s."TenantId" = d."TenantId" AND s."Code" = 'general-physician' AND d."SpecialityId" IS NULL;

                INSERT INTO "DoctorSpecialityAssignments"
                    ("Id", "TenantId", "DoctorId", "SpecialityId", "RowVersion", "CreatedAt", "IsDeleted")
                SELECT gen_random_uuid(), d."TenantId", d."Id", d."SpecialityId", decode(md5(random()::text), 'hex'), now(), FALSE
                FROM "Doctors" d
                WHERE d."SpecialityId" IS NOT NULL
                ON CONFLICT ("DoctorId", "SpecialityId") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Doctors_DoctorSpecialities_SpecialityId",
                table: "Doctors");

            migrationBuilder.DropTable(
                name: "DoctorSpecialityAssignments");

            migrationBuilder.DropTable(
                name: "DoctorSpecialities");

            migrationBuilder.DropIndex(
                name: "IX_Doctors_SpecialityId",
                table: "Doctors");

            migrationBuilder.DropColumn(
                name: "SpecialityId",
                table: "Doctors");
        }
    }
}
