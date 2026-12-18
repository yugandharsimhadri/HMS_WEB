using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

public class AppDbContext : DbContext
{
    private readonly ICurrentUserContext _currentUser;
    private readonly ICurrentTenantContext _currentTenant;
    private readonly IClock _clock;
    private readonly DbContextOptions<AppDbContext> _options;

    // All three collaborators are optional so every design-time factory and
    // every test that doesn't care about identity/tenancy/time keeps working
    // unchanged â€” a context built without one gets the null/system default,
    // the same shape as the desktop app's login-optional AppDbContext.
    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ICurrentUserContext? currentUser = null,
        ICurrentTenantContext? currentTenant = null,
        IClock? clock = null)
        : base(options)
    {
        _currentUser = currentUser ?? new NullCurrentUserContext();
        _currentTenant = currentTenant ?? new NullCurrentTenantContext();
        _clock = clock ?? new SystemClock();
        _options = options;
    }

    /// <summary>A context on the same database for the platform's maintenance of the shared
    /// masters (<see cref="PlatformTenantContext"/>): the one that may add or change a shared
    /// row. For seeders that make the shared rows exist; never handed to a clinic's code.</summary>
    internal AppDbContext ForSharedMasters() => new(_options, _currentUser, new PlatformTenantContext(), _clock);

    /// <summary>True when this context maintains the shared masters rather than serving a clinic.</summary>
    public bool MaintainsSharedMasters => _currentTenant is PlatformTenantContext;

    // Read by the global query filter below through a DbContext-instance
    // property rather than a captured local, so EF Core re-evaluates it on
    // every query instead of baking in whatever tenant was current when the
    // model was built. Public so callers that need to allocate a tenant-
    // scoped resource outside the change tracker (NumberService) can read
    // the same value the filter uses, instead of threading a second
    // tenantId parameter through everything.
    public Guid TenantId => _currentTenant.TenantId;

    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorSpeciality> DoctorSpecialities => Set<DoctorSpeciality>();
    public DbSet<DoctorSpecialityAssignment> DoctorSpecialityAssignments => Set<DoctorSpecialityAssignment>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<VisitDiagnosticRequest> VisitDiagnosticRequests => Set<VisitDiagnosticRequest>();

    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ReminderLog> ReminderLogs => Set<ReminderLog>();

    public DbSet<VaccineMaster> VaccineMasters => Set<VaccineMaster>();
    public DbSet<VaccinationRecord> VaccinationRecords => Set<VaccinationRecord>();
    public DbSet<GrowthMeasurement> GrowthMeasurements => Set<GrowthMeasurement>();
    public DbSet<PediatricProfile> PediatricProfiles => Set<PediatricProfile>();
    public DbSet<GynecProfile> GynecProfiles => Set<GynecProfile>();
    public DbSet<Pregnancy> Pregnancies => Set<Pregnancy>();
    public DbSet<AntenatalVisit> AntenatalVisits => Set<AntenatalVisit>();
    public DbSet<Procedure> Procedures => Set<Procedure>();
    public DbSet<ProcedureBill> ProcedureBills => Set<ProcedureBill>();
    public DbSet<ProcedureBillItem> ProcedureBillItems => Set<ProcedureBillItem>();

    public DbSet<DentalCase> DentalCases => Set<DentalCase>();
    public DbSet<DentalSitting> DentalSittings => Set<DentalSitting>();
    public DbSet<DentalReplacementMaster> DentalReplacementMasters => Set<DentalReplacementMaster>();
    public DbSet<DentalCaseReplacement> DentalCaseReplacements => Set<DentalCaseReplacement>();
    public DbSet<DentalCaseProcedure> DentalCaseProcedures => Set<DentalCaseProcedure>();
    public DbSet<AnesthesiaTypeMaster> AnesthesiaTypeMasters => Set<AnesthesiaTypeMaster>();
    public DbSet<DentalPackageMaster> DentalPackageMasters => Set<DentalPackageMaster>();
    public DbSet<DentalPackageItem> DentalPackageItems => Set<DentalPackageItem>();
    public DbSet<DentalPayment> DentalPayments => Set<DentalPayment>();
    public DbSet<DentalToothRecord> DentalToothRecords => Set<DentalToothRecord>();
    public DbSet<PatientMedicalHistory> PatientMedicalHistories => Set<PatientMedicalHistory>();
    public DbSet<DentalTreatmentPlan> DentalTreatmentPlans => Set<DentalTreatmentPlan>();
    public DbSet<DentalTreatmentPlanItem> DentalTreatmentPlanItems => Set<DentalTreatmentPlanItem>();
    public DbSet<DentalLabWork> DentalLabWorks => Set<DentalLabWork>();
    public DbSet<DentalXray> DentalXrays => Set<DentalXray>();
    public DbSet<DentalXrayImage> DentalXrayImages => Set<DentalXrayImage>();

    public DbSet<LabAnalyte> LabAnalytes => Set<LabAnalyte>();
    public DbSet<LabAnalyteReferenceRange> LabAnalyteReferenceRanges => Set<LabAnalyteReferenceRange>();
    public DbSet<LabResultPhrase> LabResultPhrases => Set<LabResultPhrase>();
    public DbSet<LabReportSummary> LabReportSummaries => Set<LabReportSummary>();
    public DbSet<LabReport> LabReports => Set<LabReport>();
    public DbSet<LabReportAnalyte> LabReportAnalytes => Set<LabReportAnalyte>();
    public DbSet<LabPackageMaster> LabPackageMasters => Set<LabPackageMaster>();
    public DbSet<LabPackageReport> LabPackageReports => Set<LabPackageReport>();
    public DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<LabOrderReport> LabOrderReports => Set<LabOrderReport>();
    public DbSet<LabResult> LabResults => Set<LabResult>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<StockEntry> StockEntries => Set<StockEntry>();
    public DbSet<StockEntryItem> StockEntryItems => Set<StockEntryItem>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();

    public DbSet<DiagnosticTest> DiagnosticTests => Set<DiagnosticTest>();
    public DbSet<DiagnosticBill> DiagnosticBills => Set<DiagnosticBill>();
    public DbSet<DiagnosticBillItem> DiagnosticBillItems => Set<DiagnosticBillItem>();
    public DbSet<HealthPackage> HealthPackages => Set<HealthPackage>();
    public DbSet<HealthPackageTest> HealthPackageTests => Set<HealthPackageTest>();

    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<Counter> Counters => Set<Counter>();
    public DbSet<User> Users => Set<User>();
    public DbSet<H1RegisterEntry> H1Register => Set<H1RegisterEntry>();
    public DbSet<ImportProfile> ImportProfiles => Set<ImportProfile>();
    public DbSet<VendorProductCode> VendorProductCodes => Set<VendorProductCode>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<PasswordResetCode> PasswordResetCodes => Set<PasswordResetCode>();
    public DbSet<PasswordResetTransaction> PasswordResetTransactions => Set<PasswordResetTransaction>();

    // In-patient
    public DbSet<RoomType> RoomTypes => Set<RoomType>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<IpService> IpServices => Set<IpService>();
    public DbSet<Admission> Admissions => Set<Admission>();
    public DbSet<BedStay> BedStays => Set<BedStay>();
    public DbSet<IpCharge> IpCharges => Set<IpCharge>();
    public DbSet<IpPayment> IpPayments => Set<IpPayment>();
    public DbSet<IpBill> IpBills => Set<IpBill>();
    public DbSet<IpBillLine> IpBillLines => Set<IpBillLine>();
    public DbSet<IpNote> IpNotes => Set<IpNote>();
    public DbSet<DischargeSummary> DischargeSummaries => Set<DischargeSummary>();

    /// <summary>The tenant registry itself â€” not tenant-scoped, since it is
    /// what tenant-scoping is scoped against. See Tenant's own class doc.</summary>
    public DbSet<Tenant> Tenants => Set<Tenant>();

    // Enterprise Admin watch: platform rows, counts and times only (see EnterpriseSignIn).
    public DbSet<EnterpriseSignIn> EnterpriseSignIns => Set<EnterpriseSignIn>();
    public DbSet<EnterprisePresence> EnterprisePresence => Set<EnterprisePresence>();
    public DbSet<EnterpriseIssue> EnterpriseIssues => Set<EnterpriseIssue>();
    public DbSet<EnterpriseActivity> EnterpriseActivity => Set<EnterpriseActivity>();
    // Festive themes: platform-wide, one row per kind (FestiveThemeService).
    public DbSet<FestiveTheme> FestiveThemes => Set<FestiveTheme>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every DateTime in this schema is clinic-local wall-clock time with
        // no offset, ported as-is from the desktop (which wrote DateTime.Now
        // to SQLite, and later to SQL Server's datetime2). The client sends
        // "2026-09-19T08:58:00" and expects the same string back.
        //
        // Npgsql's default maps DateTime to `timestamp with time zone` and
        // refuses to write a value whose Kind is not Utc â€” which is every
        // value this application produces. `timestamp without time zone` is
        // the column type that means what the data means: a wall-clock time,
        // stored and returned unchanged, Kind=Unspecified on the way back out
        // exactly as datetime2 was. Set once here for every DateTime and
        // DateTime? property, rather than per column where one could be
        // missed. The real fix â€” a per-tenant timezone and UTC storage â€” is
        // SAAS_MIGRATION.md finding 4, and the provider move does not change it.
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
        configurationBuilder.Properties<DateTime?>().HaveColumnType("timestamp without time zone");

        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Money: numeric(12,2) â€” plenty for a clinic, and a real decimal that
        // adds up exactly, which is the whole reason nothing here is a float.
        foreach (var property in b.Model.GetEntityTypes()
                     .SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            property.SetPrecision(12);
            property.SetScale(2);
        }

        b.Entity<Patient>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.PatientNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Phone });
            e.HasIndex(x => new { x.TenantId, x.Name });
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            // Digits only, backwards, kept by the database; searched by
            // OpdService.GetPatientsByPhoneAsync as "starts with" and "equals", which this
            // index answers within the clinic (text_pattern_ops: LIKE 'x%' whatever the collation).
            // The "anywhere in the text" (trigram) indexes on the name, phone and patient
            // number are made in the ScaleIndexes migration (EF cannot model them).
            e.Property(x => x.PhoneDigitsReversed)
                .HasComputedColumnSql("""reverse(regexp_replace("Phone", '[^0-9]', '', 'g'))""", stored: true);
            e.HasIndex(x => new { x.TenantId, x.PhoneDigitsReversed })
                .HasOperators(null, "text_pattern_ops");
            e.Ignore(x => x.Display);
        });

        // The speciality master. One code per clinic: the code is what the
        // software keys off, so two rows with it would make that ambiguous.
        b.Entity<DoctorSpeciality>(e => e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique());

        b.Entity<Doctor>(e =>
        {
            e.HasOne<DoctorSpeciality>().WithMany()
                .HasForeignKey(x => x.SpecialityId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.SpecialityIds);
        });

        // A doctor's specialities - one row each. Unique per pair; removing a
        // doctor's speciality hard-deletes its row (a link, not a record).
        b.Entity<DoctorSpecialityAssignment>(e =>
        {
            e.HasIndex(x => new { x.DoctorId, x.SpecialityId }).IsUnique();
            e.HasIndex(x => x.SpecialityId);
            e.HasOne<Doctor>().WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<DoctorSpeciality>().WithMany()
                .HasForeignKey(x => x.SpecialityId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Visit>(e =>
        {
            e.Ignore(x => x.FeeNet);
            e.HasIndex(x => new { x.TenantId, x.VisitNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ScheduledOn });

            // Revenue is counted on the day a fee was *paid*, which is a
            // different date from the one above and needs its own index â€”
            // without it the dashboard's daily takings scanned every visit
            // the clinic has ever recorded.
            e.HasIndex(x => new { x.TenantId, x.FeePaidOn });

            // The reminder call sheet reads follow-ups by their due date.
            e.HasIndex(x => new { x.TenantId, x.FollowUpOn });

            e.HasOne(x => x.Patient).WithMany(p => p.Visits)
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Doctor).WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Prescription).WithOne(p => p.Visit)
                .HasForeignKey(p => p.VisitId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.DiagnosticRequests).WithOne(r => r.Visit)
                .HasForeignKey(r => r.VisitId).OnDelete(DeleteBehavior.Cascade);

            // Advisory back-reference to the Appointment that produced this
            // visit, if any â€” no navigation property either side, same shape
            // as DiagnosticBillItem.TestId below. Deleting the appointment
            // later must never cascade into deleting the visit it produced.
            e.HasOne<Appointment>().WithMany()
                .HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.SetNull);

            // The paid visit a review rides on. Restrict, not Cascade: deleting
            // the paying visit must never take its free follow-ups with it, and
            // in practice a paid visit cannot be removed at all.
            e.HasOne(x => x.FeeWaivedAgainstVisit).WithMany()
                .HasForeignKey(x => x.FeeWaivedAgainstVisitId).OnDelete(DeleteBehavior.Restrict);

            // The package bill whose consultation this visit is. Restrict: a
            // package bill whose consultation was used cannot be deleted
            // (DiagnosticsService refuses first, with a reason).
            e.HasOne<DiagnosticBill>().WithMany()
                .HasForeignKey(x => x.PackageBillId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.PackageBillId);
            // A lab package's consultation, the same way (PathologyLabService
            // refuses to take a used package off its order).
            e.HasOne<LabOrder>().WithMany()
                .HasForeignKey(x => x.PackageLabOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.PackageLabOrderId);

            // Looked up on every booking once a doctor turns the scheme on:
            // "has this patient already paid this doctor inside a live window?"
            e.HasIndex(x => new { x.PatientId, x.DoctorId, x.FreeFollowUpUntil });

            e.Ignore(x => x.IsWaiting);
            e.Ignore(x => x.PatientLine);
            e.Ignore(x => x.FeeBadge);
            e.Ignore(x => x.RowSummary);
            e.Ignore(x => x.WaitedFor);
            e.Ignore(x => x.IsReview);
            e.Ignore(x => x.IsPackageConsultation);
            e.Ignore(x => x.FeeSettled);
            e.Ignore(x => x.VisitKind);
            e.Ignore(x => x.CanCollectFee);
        });

        b.Entity<Doctor>(e => e.Ignore(x => x.NameWithQualification));

        b.Entity<Product>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Name });

            // The same medicine twice splits its stock and shows up twice at the
            // counter. A partial unique index so a removed record does not block
            // the name being used again. Scoped to tenant like every other
            // uniqueness constraint below â€” two clinics can each have their own
            // "Paracetamol 500mg".
            //
            // The predicate is raw SQL, so it is written in PostgreSQL's own
            // dialect: double-quoted identifier, boolean literal. On SQL
            // Server this exact line was the one that bit â€” a differently
            // quoted filter succeeded under `dotnet ef` and silently failed
            // under sqlcmd, leaving a database that looked migrated without
            // this guarantee. PostgreSQL has one quoting rule everywhere, so
            // that class of failure is gone; the lesson stands that this is
            // the only provider-specific SQL in the model, and it lives here.
            e.HasIndex(x => new { x.TenantId, x.SearchKey })
             .IsUnique()
             .HasFilter("\"IsDeleted\" = false");

            // The loose key beside the strict one. Not unique on purpose - see
            // Product.NearKeyFor. It only has to be quick to look up, because
            // every save asks it "is there already something like this?".
            e.HasIndex(x => new { x.TenantId, x.NearKey });

            e.Ignore(x => x.StockOnHand);
            e.Ignore(x => x.PackDescription);
            e.Ignore(x => x.UnitPriceLabel);
            e.Ignore(x => x.PackPriceLabel);
            e.Ignore(x => x.RackLabel);
            e.Ignore(x => x.Shortage);
        });

        b.Entity<Batch>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.BatchNo });
            e.HasOne(x => x.Product).WithMany(p => p.Batches)
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsExpired);
            e.Ignore(x => x.Display);
            e.Ignore(x => x.UnitPrice);
            e.Ignore(x => x.OnHand);
            e.Ignore(x => x.Returnable);
            e.Ignore(x => x.DaysToExpiry);
            e.Ignore(x => x.EffectivePackCost);
        });

        b.Entity<StockAdjustment>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.AdjustedOn });
            e.HasOne(x => x.Batch).WithMany()
                .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.Change);
            e.Ignore(x => x.Direction);
        });

        b.Entity<VendorProductCode>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.VendorProfile, x.Code }).IsUnique();
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StockEntry>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.EntryNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.SupplierInvoiceNo });
            e.Ignore(x => x.WasImported);
            e.HasMany(x => x.Items).WithOne(i => i.StockEntry)
                .HasForeignKey(i => i.StockEntryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StockEntryItem>(e =>
        {
            e.Ignore(x => x.LineTotal);
            e.Ignore(x => x.UnitsReceived);
        });

        b.Entity<SaleItem>(e => e.Ignore(x => x.QuantityDescription));

        b.Entity<Sale>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BillNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BillDate });
            e.HasIndex(x => x.AdmissionId);
            e.HasOne<Admission>().WithMany()
                .HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne(i => i.Sale)
                .HasForeignKey(i => i.SaleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DiagnosticTest>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Name });
            e.HasOne<LabReport>().WithMany()
                .HasForeignKey(x => x.LabReportId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DiagnosticBill>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BillNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BillDate });
            e.HasIndex(x => x.AdmissionId);
            e.HasIndex(x => new { x.PatientId, x.PackageId });
            e.HasOne<Admission>().WithMany()
                .HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Visit).WithMany()
                .HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items).WithOne(i => i.Bill)
                .HasForeignKey(i => i.BillId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<HealthPackage>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Name });
            e.HasMany(x => x.Tests).WithOne(t => t.Package)
                .HasForeignKey(t => t.PackageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Doctor>().WithMany()
                .HasForeignKey(x => x.ConsultationDoctorId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<HealthPackageTest>(e =>
        {
            e.HasOne<DiagnosticTest>().WithMany()
                .HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DiagnosticBillItem>(e =>
        {
            e.HasOne<DiagnosticTest>().WithMany()
                .HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<VisitDiagnosticRequest>(e =>
        {
            e.HasOne(x => x.Test).WithMany()
                .HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Appointment>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.AppointmentNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ScheduledOn });
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Doctor).WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);

            // Self-referencing â€” the chain of reschedules a slot went
            // through. No navigation property; RescheduledFromId is only
            // ever read back, never joined against.
            //
            // NoAction, not SetNull. SQL Server refused ON DELETE SET NULL
            // (and CASCADE) on a self-referencing foreign key outright â€” it
            // could not prove the chain terminates, so it rejected the whole
            // constraint as a possible cycle. PostgreSQL would accept SET
            // NULL here, but there is no reason to change it: rows are
            // soft-deleted (IsDeleted), so the hard delete this behaviour
            // would govern does not happen, and a dangling RescheduledFromId
            // is read back as "no earlier appointment" either way.
            e.HasOne<Appointment>().WithMany()
                .HasForeignKey(x => x.RescheduledFromId).OnDelete(DeleteBehavior.NoAction);

            e.Ignore(x => x.IsPending);
        });

        b.Entity<ReminderLog>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.DueOn });
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsActioned);
        });

        b.Entity<VaccineMaster>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<VaccinationRecord>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Vaccine).WithMany()
                .HasForeignKey(x => x.VaccineId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Batch).WithMany()
                .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<GrowthMeasurement>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Visit>().WithMany()
                .HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PediatricProfile>(e =>
        {
            e.HasIndex(x => x.PatientId).IsUnique();
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
        });

        // â”€â”€ Gynecology (doctors and admin only, at the API) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        b.Entity<GynecProfile>(e =>
        {
            e.HasIndex(x => x.PatientId).IsUnique();
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Pregnancy>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.Property(x => x.BabyWeightKg).HasPrecision(6, 3);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Patient>().WithMany()
                .HasForeignKey(x => x.BabyPatientId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Visits).WithOne(v => v.Pregnancy)
                .HasForeignKey(v => v.PregnancyId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AntenatalVisit>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.VisitedOn });
            e.Property(x => x.WeightKg).HasPrecision(6, 2);
            e.Property(x => x.FundalHeightCm).HasPrecision(5, 1);
            e.Property(x => x.HbGdl).HasPrecision(4, 1);
        });

        // â”€â”€ In-patient â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        b.Entity<RoomType>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<Bed>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BedNo }).IsUnique().HasFilter("\"IsDeleted\" = false");
            e.HasOne(x => x.RoomType).WithMany()
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<IpService>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<Admission>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.IpNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.AdmittedOn });
            e.HasIndex(x => new { x.TenantId, x.DischargedOn });
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Doctor).WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Bed).WithMany()
                .HasForeignKey(x => x.BedId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Visit>().WithMany()
                .HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Stays).WithOne()
                .HasForeignKey(s => s.AdmissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Charges).WithOne()
                .HasForeignKey(c => c.AdmissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne()
                .HasForeignKey(p => p.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<BedStay>(e =>
        {
            e.HasOne(x => x.Bed).WithMany()
                .HasForeignKey(x => x.BedId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<IpCharge>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.ChargeDate });
            e.HasOne<IpService>().WithMany()
                .HasForeignKey(x => x.IpServiceId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Doctor>().WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<IpPayment>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.ReceiptNo }).IsUnique();
            // The Collections report reads money by the day it arrived.
            e.HasIndex(x => new { x.TenantId, x.PaidOn });
        });

        b.Entity<IpBill>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BillNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BilledOn });
            e.HasOne(x => x.Admission).WithMany()
                .HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne()
                .HasForeignKey(l => l.BillId).OnDelete(DeleteBehavior.Cascade);
            // At most one live bill per admission; cancelled ones are kept beside it.
            e.HasIndex(x => x.AdmissionId).IsUnique()
                .HasFilter("\"Status\" = 1 AND \"IsDeleted\" = false")
                .HasDatabaseName("IX_IpBills_OneFinalPerAdmission");
            e.Property(x => x.Status).HasConversion<int>();
        });

        b.Entity<IpBillLine>(e => e.Property(x => x.Quantity).HasPrecision(10, 2));

        b.Entity<IpNote>(e => e.HasIndex(x => new { x.AdmissionId, x.WrittenOn }));

        b.Entity<DischargeSummary>(e => e.HasIndex(x => x.AdmissionId).IsUnique().HasFilter("\"IsDeleted\" = false"));

        b.Entity<Procedure>(e => e.HasIndex(x => new { x.TenantId, x.Department, x.Name }));

        b.Entity<ProcedureBill>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BillNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BillDate });
            e.HasIndex(x => x.AdmissionId);
            e.HasOne<Admission>().WithMany()
                .HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Visit).WithMany()
                .HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items).WithOne(i => i.Bill)
                .HasForeignKey(i => i.BillId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProcedureBillItem>(e =>
        {
            e.HasOne<Procedure>().WithMany()
                .HasForeignKey(x => x.ProcedureId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalCase>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Doctor).WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Procedure>().WithMany()
                .HasForeignKey(x => x.ProcedureId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<DentalPackageMaster>().WithMany()
                .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Procedures).WithOne()
                .HasForeignKey(p => p.DentalCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Sittings).WithOne(s => s.DentalCase)
                .HasForeignKey(s => s.DentalCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Replacements).WithOne(r => r.DentalCase)
                .HasForeignKey(r => r.DentalCaseId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Payments).WithOne(p => p.DentalCase)
                .HasForeignKey(p => p.DentalCaseId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.GrossCost);
            e.Ignore(x => x.TotalCost);
            e.Ignore(x => x.AmountPaid);
            e.Ignore(x => x.Balance);
        });

        b.Entity<DentalSitting>(e =>
        {
            e.HasOne(x => x.Doctor).WithMany()
                .HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AnesthesiaTypeMaster>().WithMany()
                .HasForeignKey(x => x.AnesthesiaTypeId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalReplacementMaster>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<DentalCaseProcedure>(e =>
        {
            e.HasOne<Procedure>().WithMany()
                .HasForeignKey(x => x.ProcedureId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalCaseReplacement>(e =>
        {
            e.HasOne<DentalReplacementMaster>().WithMany()
                .HasForeignKey(x => x.ReplacementId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AnesthesiaTypeMaster>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<DentalPackageMaster>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<DentalPackageItem>(e =>
        {
            e.HasOne(x => x.Package).WithMany()
                .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Procedure>().WithMany()
                .HasForeignKey(x => x.ProcedureId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalPayment>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.ReceiptNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.PaidOn });
        });

        b.Entity<DentalToothRecord>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.PatientId, x.Tooth });
            e.Property(x => x.Tooth).HasMaxLength(4);
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PatientMedicalHistory>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.PatientId });
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DentalTreatmentPlan>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne(i => i.Plan).HasForeignKey(i => i.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.Total);
        });

        b.Entity<DentalTreatmentPlanItem>(e =>
        {
            e.HasOne<Procedure>().WithMany().HasForeignKey(x => x.ProcedureId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<DentalCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalLabWork>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<DentalCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DentalXray>(e =>
        {
            e.HasIndex(x => x.PatientId);
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<DentalCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.SetNull);
            e.Ignore(x => x.HasImage);
        });

        b.Entity<DentalXrayImage>(e =>
        {
            e.HasIndex(x => x.XrayId);
            e.HasOne<DentalXray>().WithMany().HasForeignKey(x => x.XrayId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LabAnalyte>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<LabAnalyteReferenceRange>(e =>
        {
            e.HasOne(x => x.Analyte).WithMany()
                .HasForeignKey(x => x.AnalyteId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LabResultPhrase>(e =>
        {
            e.HasOne(x => x.Analyte).WithMany()
                .HasForeignKey(x => x.AnalyteId).OnDelete(DeleteBehavior.Cascade);

            // Read one analyte's phrases at a time, in the order they are
            // offered, so the index leads with the clinic as every clinic
            // table's must.
            e.HasIndex(x => new { x.TenantId, x.AnalyteId, x.SequenceOrder });
        });

        b.Entity<LabReport>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<LabReportSummary>(e =>
        {
            e.HasOne(x => x.Report).WithMany()
                .HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);

            // One test's summaries at a time, in the order they are offered;
            // led by the clinic, as every clinic table's index must be.
            e.HasIndex(x => new { x.TenantId, x.ReportId, x.SequenceOrder });
        });

        b.Entity<LabReportAnalyte>(e =>
        {
            e.HasOne(x => x.Report).WithMany()
                .HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Analyte).WithMany()
                .HasForeignKey(x => x.AnalyteId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LabPackageMaster>(e => e.HasIndex(x => new { x.TenantId, x.Name }));

        b.Entity<LabPackageReport>(e =>
        {
            e.HasOne(x => x.Package).WithMany()
                .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Report).WithMany()
                .HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.HasIndex(x => new { x.TenantId, x.At });
            e.HasIndex(x => x.PatientId);
        });

        b.Entity<LabOrder>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.OrderNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.OrderDate });
            e.HasIndex(x => x.AdmissionId);
            e.HasOne<Admission>().WithMany()
                .HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Patient).WithMany()
                .HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Visit).WithMany()
                .HasForeignKey(x => x.VisitId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<LabPackageMaster>().WithMany()
                .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.DentalCaseId);
            e.HasOne<DentalCase>().WithMany()
                .HasForeignKey(x => x.DentalCaseId).OnDelete(DeleteBehavior.Restrict);
            // A Diagnostics bill is deleted outright; its lab order is soft-deleted first and
            // keeps the bill's number, so the link is let go rather than blocking the delete.
            e.HasIndex(x => x.DiagnosticBillId);
            e.HasOne<DiagnosticBill>().WithMany()
                .HasForeignKey(x => x.DiagnosticBillId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Doctor>().WithMany()
                .HasForeignKey(x => x.RequestedByDoctorId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Reports).WithOne(r => r.Order)
                .HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LabOrderReport>(e =>
        {
            e.HasOne<LabReport>().WithMany()
                .HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Results).WithOne(r => r.OrderReport)
                .HasForeignKey(r => r.OrderReportId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LabResult>(e =>
        {
            e.HasOne<LabAnalyte>().WithMany()
                .HasForeignKey(x => x.AnalyteId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Setting>(e => e.HasIndex(x => new { x.TenantId, x.Key }).IsUnique());

        // The atomic-numbering fix (SAAS_MIGRATION.md finding 1) leans on
        // this constraint directly: NextAsync does an UPDATE ... RETURNING
        // against the row this index identifies, so two concurrent callers
        // for the same tenant+counter serialize on it instead of racing in
        // memory.
        b.Entity<Counter>(e => e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique());

        b.Entity<PasswordResetCode>(e =>
        {
            // Every lookup is "the live codes for this user", and the sweep
            // that expires them reads the same rows.
            e.HasIndex(x => new { x.UserId, x.ExpiresOn });
        });

        b.Entity<PasswordResetTransaction>(e =>
        {
            // Every step after the first finds the row by the browser's token.
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.Provider).HasMaxLength(16);
            e.Property(x => x.ChallengeId).HasMaxLength(64);
            e.Property(x => x.GrantHandle).HasMaxLength(512);
            e.Property(x => x.Stage).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<User>(e =>
        {
            // Globally unique, not per-tenant: a username carries its own
            // clinic ("reception@twinkle" â€” see UserName), which is what lets
            // sign-in take a username and a password and nothing else. The
            // index is what makes that a guarantee rather than a convention,
            // and it is deliberately outside the tenant filter so two clinics
            // cannot both claim the same string.
            e.HasIndex(x => x.Username).IsUnique();
            e.Ignore(x => x.Display);
        });

        b.Entity<ImportProfile>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            e.Ignore(x => x.SplitDateFormats);
            e.Ignore(x => x.SplitExpiryFormats);
        });

        b.Entity<Tenant>(e => e.HasIndex(x => x.Slug).IsUnique());

        // The watch tables. Led by the clinic like every other index (ScaleTests); the unique
        // ones are what the minute-by-minute upserts in EnterpriseWatch conflict on.
        b.Entity<EnterpriseSignIn>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.At });
            e.Property(x => x.Username).HasMaxLength(150);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Device).HasConversion<string>().HasMaxLength(10);
        });
        b.Entity<EnterprisePresence>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.UserId, x.BucketStart }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BucketStart });
            e.Property(x => x.Device).HasConversion<string>().HasMaxLength(10);
        });
        b.Entity<EnterpriseIssue>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.UserId, x.BucketStart, x.Kind, x.Area }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.BucketStart });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Area).HasMaxLength(120);
        });
        b.Entity<EnterpriseActivity>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.BucketStart });
            e.Property(x => x.Kind).HasMaxLength(30);
        });

        // Festive themes. Belongs to no clinic, so it has no TenantId and no query filter; the
        // two rows are seeded off and dated for the coming season, for support to switch on.
        b.Entity<FestiveTheme>(e =>
        {
            e.HasIndex(x => x.Kind).IsUnique();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Greeting).HasMaxLength(SivayaanHMS.Data.Enterprise.FestiveThemeRules.GreetingMax);
            e.Property(x => x.GreetingLocal).HasMaxLength(SivayaanHMS.Data.Enterprise.FestiveThemeRules.GreetingMax);
            e.Property(x => x.UpdatedBy).HasMaxLength(150);
            e.HasData(
                new FestiveTheme
                {
                    Id = new Guid("6f1c2a52-6d4e-4b8e-9a51-0c1d2e3f4a01"), Kind = FestiveKind.Christmas, IsOn = false,
                    StartsOn = new DateTime(2026, 12, 20), EndsOn = new DateTime(2027, 1, 1),
                    Greeting = "Merry Christmas from {clinic}", EveryClinic = true, ClinicIds = [],
                },
                new FestiveTheme
                {
                    Id = new Guid("6f1c2a52-6d4e-4b8e-9a51-0c1d2e3f4a02"), Kind = FestiveKind.Sankranthi, IsOn = false,
                    StartsOn = new DateTime(2027, 1, 13), EndsOn = new DateTime(2027, 1, 17),
                    Greeting = "Happy Makara Sankranthi from {clinic}", GreetingLocal = "మకర సంక్రాంతి శుభాకాంక్షలు",
                    EveryClinic = true, ClinicIds = [],
                });
        });

        // What the watch counts: each kind of record a clinic makes, per clinic since a time
        // (EnterpriseRollup.Kinds). Patients already has this index, above.
        foreach (var type in new[] { typeof(Visit), typeof(Appointment), typeof(Sale), typeof(DiagnosticBill), typeof(LabOrder),
                     typeof(ProcedureBill), typeof(DentalCase), typeof(VaccinationRecord), typeof(Admission) })
            b.Entity(type).HasIndex(nameof(BaseEntity.TenantId), nameof(BaseEntity.CreatedAt));

        // Every entity gets the same two-part read filter â€” soft delete and
        // tenant isolation â€” applied here once via reflection rather than
        // per query. This is the plan's own recommendation (SAAS_MIGRATION.md
        // decision 1): a single missing filter on the desktop's per-call-site
        // "!IsDeleted" pattern was low-risk; the same gap here would leak one
        // clinic's patients into another's screen. Applying it structurally
        // to every BaseEntity type makes "forgot the filter" impossible
        // rather than merely tested-against.
        foreach (var entityType in b.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType)) continue;

            SetTenantAndSoftDeleteFilterMethod
                .MakeGenericMethod(entityType.ClrType)
                .Invoke(this, [b]);

            // RowVersion is a plain bytea this context regenerates itself in
            // Stamp() below on every insert/update, not a server-maintained
            // column (PostgreSQL's xmin could stand in, but it is a system
            // column EF Core cannot round-trip through this same property).
            // Marking it a concurrency token is what makes EF Core include
            // the old value in the WHERE clause and throw
            // DbUpdateConcurrencyException when a save touches a row someone
            // else already changed.
            b.Entity(entityType.ClrType).Property(nameof(BaseEntity.RowVersion)).IsConcurrencyToken();
        }

        base.OnModelCreating(b);
    }

    private static readonly MethodInfo SetTenantAndSoftDeleteFilterMethod =
        typeof(AppDbContext).GetMethod(nameof(SetTenantAndSoftDeleteFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private void SetTenantAndSoftDeleteFilter<TEntity>(ModelBuilder b) where TEntity : BaseEntity
    {
        // A shared master (ISharedMaster) shows the clinic its own rows and the shared ones
        // (no clinic's); Stamp() below keeps the shared ones out of any clinic's hands.
        if (typeof(ISharedMaster).IsAssignableFrom(typeof(TEntity)))
            b.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted && (e.TenantId == TenantId || e.TenantId == SharedMasters.Owner));
        else
            b.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted && e.TenantId == TenantId);
    }

    public override int SaveChanges()
    {
        Stamp();
        var settingsChanged = SettingsChanged();
        var boardChanged = BoardChanged();
        var saved = base.SaveChanges();
        if (settingsChanged) SettingsCache.Forget(this);
        if (settingsChanged || boardChanged) WaitingBoardCache.Forget(this);
        return saved;
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        Stamp();
        var settingsChanged = SettingsChanged();
        var boardChanged = BoardChanged();
        var saved = await base.SaveChangesAsync(ct);
        // After the save, not before: a read in between would cache the old value again.
        if (settingsChanged) SettingsCache.Forget(this);
        if (settingsChanged || boardChanged) WaitingBoardCache.Forget(this);
        return saved;
    }

    private bool SettingsChanged() => ChangeTracker.Entries<Setting>()
        .Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

    /// <summary>Whether this save touches anything the waiting-room board is built
    /// from, so the kept board is dropped and the next ask rebuilds it. A token moved
    /// to In consultation at the desk is then on the television at its next poll.</summary>
    private bool BoardChanged() => ChangeTracker.Entries()
        .Any(e => e.Entity is Visit or Doctor
                  && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

    private void Stamp()
    {
        var userId = _currentUser.UserId;
        var now = _clock.Now;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            // Shared master rows (no clinic's) are the platform's alone. A clinic's code - or
            // a request with no clinic at all, which also runs as "no clinic" - may read them
            // but never add, change or delete one; it adds its own rows instead.
            if (entry.Entity is ISharedMaster && !MaintainsSharedMasters)
            {
                var shared = entry.State == EntityState.Added
                    ? _currentTenant.TenantId == SharedMasters.Owner
                    : entry.Property(e => e.TenantId).OriginalValue == SharedMasters.Owner;
                if (shared && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException(SharedMasters.ReadOnlyMessage);
            }

            if (entry.State == EntityState.Added)
            {
                // Always the context's current tenant, never whatever the
                // caller happened to set â€” see ICurrentTenantContext.
                entry.Entity.TenantId = _currentTenant.TenantId;
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedByUserId = userId;
            }

            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedByUserId = userId;
            }

            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.RowVersion = Guid.NewGuid().ToByteArray();
            }
        }
    }
}
