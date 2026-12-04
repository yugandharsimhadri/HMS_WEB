using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SivayaanHMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class Gynecology : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GynecProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Gravida = table.Column<int>(type: "integer", nullable: true),
                    Para = table.Column<int>(type: "integer", nullable: true),
                    Living = table.Column<int>(type: "integer", nullable: true),
                    Abortions = table.Column<int>(type: "integer", nullable: true),
                    PreviousCaesareans = table.Column<int>(type: "integer", nullable: true),
                    MenarcheAge = table.Column<int>(type: "integer", nullable: true),
                    CycleLengthDays = table.Column<int>(type: "integer", nullable: true),
                    CycleRegular = table.Column<bool>(type: "boolean", nullable: true),
                    RhNegative = table.Column<bool>(type: "boolean", nullable: true),
                    Contraception = table.Column<string>(type: "text", nullable: true),
                    PastHistory = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_GynecProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GynecProfiles_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Pregnancies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Lmp = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ScanEdd = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RiskNotes = table.Column<string>(type: "text", nullable: true),
                    CompletedMilestones = table.Column<string>(type: "text", nullable: true),
                    OutcomeOn = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Outcome = table.Column<int>(type: "integer", nullable: true),
                    BabyGender = table.Column<int>(type: "integer", nullable: true),
                    BabyWeightKg = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: true),
                    BabyPatientId = table.Column<Guid>(type: "uuid", nullable: true),
                    OutcomeNotes = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_Pregnancies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pregnancies_Patients_BabyPatientId",
                        column: x => x.BabyPatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Pregnancies_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AntenatalVisits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PregnancyId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitedOn = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    WeightKg = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    BloodPressure = table.Column<string>(type: "text", nullable: true),
                    FundalHeightCm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    FetalHeartRate = table.Column<int>(type: "integer", nullable: true),
                    Presentation = table.Column<string>(type: "text", nullable: true),
                    Oedema = table.Column<bool>(type: "boolean", nullable: true),
                    UrineAlbumin = table.Column<string>(type: "text", nullable: true),
                    UrineSugar = table.Column<string>(type: "text", nullable: true),
                    HbGdl = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    NextVisitOn = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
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
                    table.PrimaryKey("PK_AntenatalVisits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AntenatalVisits_Pregnancies_PregnancyId",
                        column: x => x.PregnancyId,
                        principalTable: "Pregnancies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AntenatalVisits_PregnancyId",
                table: "AntenatalVisits",
                column: "PregnancyId");

            migrationBuilder.CreateIndex(
                name: "IX_AntenatalVisits_VisitedOn",
                table: "AntenatalVisits",
                column: "VisitedOn");

            migrationBuilder.CreateIndex(
                name: "IX_GynecProfiles_PatientId",
                table: "GynecProfiles",
                column: "PatientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pregnancies_BabyPatientId",
                table: "Pregnancies",
                column: "BabyPatientId");

            migrationBuilder.CreateIndex(
                name: "IX_Pregnancies_PatientId",
                table: "Pregnancies",
                column: "PatientId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AntenatalVisits");

            migrationBuilder.DropTable(
                name: "GynecProfiles");

            migrationBuilder.DropTable(
                name: "Pregnancies");
        }
    }
}
