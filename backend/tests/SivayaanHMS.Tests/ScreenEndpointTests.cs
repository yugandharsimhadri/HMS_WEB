using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The one-call-per-screen endpoints say exactly what the separate ones they stand in for say -
/// compared as the JSON the screen receives, on the same data - and nothing to another clinic.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class ScreenEndpointTests : IAsyncLifetime
{
    /// <summary>As Program.cs sends it.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
    };

    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _visit = Guid.NewGuid();
    private readonly Guid _paracetamol = Guid.NewGuid();
    private readonly Guid _dolo650 = Guid.NewGuid();
    private Guid _bill;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await SetModulesAsync(on: true);

        var today = DateTime.Today.AddHours(9);
        var report = Guid.NewGuid();
        var test = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant))
        {
            db.Patients.Add(new Patient { Id = _patient, PatientNo = "S00001", Name = "Meena Rao", Phone = "9876500021", Age = 6, DateOfBirth = DateTime.Today.AddYears(-6), Address = "12 Temple Street", Allergies = "Sulpha", Gender = Gender.Female });
            db.Patients.Add(new Patient { PatientNo = "S00002", Name = "Meenakshi", Phone = "9876500022", Age = 30 });
            db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Anil", ConsultationFee = 300m });
            var visit = new Visit { Id = _visit, VisitNo = "V1", TokenNo = 1, PatientId = _patient, DoctorId = _doctor, ScheduledOn = today, Complaint = "Cough" };
            visit.Prescription.Add(new PrescriptionItem { MedicineName = "Paracetamol", ProductId = _paracetamol, Quantity = 10 });
            visit.DiagnosticRequests.Add(new VisitDiagnosticRequest { TestName = "ESR" });
            db.Visits.Add(visit);
            db.VaccineMasters.Add(new VaccineMaster { Name = "MMR", DoseNumber = 1, RecommendedAgeDays = 270, Active = true });
            db.VaccinationRecords.Add(new VaccinationRecord { PatientId = _patient, PatientName = "Meena Rao", VaccineName = "BCG", DoseNumber = 1, GivenOn = today.AddYears(-6) });
            db.GrowthMeasurements.Add(new GrowthMeasurement { PatientId = _patient, MeasuredOn = today, WeightKg = 19.5m, HeightCm = 112 });

            db.LabReports.Add(new LabReport { Id = report, Name = "ESR", Category = "Hematology", Price = 100m, Active = true });
            db.DiagnosticTests.Add(new DiagnosticTest { Id = test, Name = "ESR", Category = "Hematology", Price = 120m, LabReportId = report });

            Product P(Guid id, string name, string strength, params int[] stock)
            {
                var p = new Product { Id = id, Name = name, Strength = strength, SearchKey = $"{name}|{strength}", PackSize = "10s", UnitsPerPack = 10, AllowLooseSale = true, GstRate = 12m, IsActive = true };
                var n = 0;
                foreach (var q in stock) p.Batches.Add(new Batch { BatchNo = $"{name}{++n}", ExpiryDate = DateTime.Today.AddMonths(6 + n), QtyOnHand = q, Mrp = 20m + n, UnitsPerPack = 10 });
                return p;
            }
            db.Products.Add(P(_paracetamol, "Paracetamol", "500 mg", 5, 40));
            db.Products.Add(P(_dolo650, "Dolo", "650 mg", 30));
            db.Products.Add(P(Guid.NewGuid(), "Dolo", "500 mg", 30));
            db.Products.Add(P(Guid.NewGuid(), "Dolopar", "500 mg"));
            await db.SaveChangesAsync();
        }

        var bill = await Diagnostics().SaveBillAsync(new DiagnosticBill
        {
            PatientId = _patient, PatientName = "Meena Rao", PatientNo = "S00001", BillDate = today, PaymentMode = PaymentMode.Cash,
        }, [new DiagnosticBillLine { TestId = test, TestName = "ESR", Price = 120m, Quantity = 1 }], sendToLab: true);
        _bill = bill.Id;

        await Records().SetToothAsync(_patient, "11", DentalToothCondition.Decayed, "deep");
        await Records().SaveMedicalHistoryAsync(_patient, [DentalRecordsService.MedicalConditions[0]], "on tablets", "dr");
    }

    public Task DisposeAsync() { _db.Dispose(); return Task.CompletedTask; }

    private Task SetModulesAsync(bool on) => new SettingsService(_db.CreateFactory(_tenant)).SaveGeneralAsync(new GeneralSettings
    {
        DiagnosticsEnabled = on, PathologyLabEnabled = on, PediatricsEnabled = on, DentistEnabled = on, InpatientEnabled = on,
    });

    // ── Services and controllers, for this clinic or another ───────────────

    private OpdService Opd(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), _clock, NullLogger<OpdService>.Instance);
    private PharmacyService Pharmacy(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), _clock, NullLogger<PharmacyService>.Instance);
    private DiagnosticsService Diagnostics(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant));
    private PediatricsService Pediatrics(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), _clock, NullLogger<PediatricsService>.Instance);
    private SettingsService Settings(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant));
    private InpatientService Inpatient(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), Settings(t), _clock);
    private DentistService Dentist(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), _clock);
    private DentalRecordsService Records(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), Dentist(t), _clock);
    private LabResultsService Lab(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant));

    private static T As<T>(T controller, UserRole role = UserRole.Doctor) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role.ToString())], "test")),
            },
        };
        return controller;
    }

    private PatientsController Patients(UserRole role = UserRole.Doctor, Guid? t = null)
        => As(new PatientsController(Opd(t), _db.CreateFactory(t ?? _tenant)), role);

    private async Task<PatientRecord> RecordAsync(UserRole role = UserRole.Doctor, Guid? t = null)
        => Body(await Patients(role, t).Record(_patient, Pharmacy(t), Diagnostics(t), Pediatrics(t), Inpatient(t), Lab(t), Settings(t),
            NullLogger<PatientsController>.Instance));

    private static T Body<T>(ActionResult<T> result)
        => result.Value ?? (T)Assert.IsAssignableFrom<ObjectResult>(result.Result).Value!;

    private static void Same(object? expected, object? actual)
        => Assert.Equal(JsonSerializer.Serialize(expected, Json), JsonSerializer.Serialize(actual, Json));

    // ── The patient register ───────────────────────────────────────────────

    [Fact]
    public async Task A_patients_record_is_the_six_lists_the_screen_used_to_ask_for()
    {
        var record = await RecordAsync();
        Assert.Empty(record.NotLoaded);
        Assert.Single(record.Visits!);
        Assert.Single(record.DiagnosticBills!);
        Same(await Opd().GetPatientHistoryAsync(_patient), record.Visits);
        Same(await Pharmacy().GetSalesByPatientAsync(_patient), record.Sales);
        Same(await Diagnostics().GetBillsByPatientAsync(_patient), record.DiagnosticBills);
        Same(await Pediatrics().GetVaccinationHistoryAsync(_patient), record.Vaccinations);
        Same(await Pediatrics().GetGrowthHistoryAsync(_patient), record.Growth);
        Same(await Inpatient().GetAdmissionsByPatientAsync(_patient), record.Stays);
        Same(await Lab().GetForPatientAsync(_patient), record.LabResults);
        Assert.Equal("ESR", Assert.Single(Assert.Single(record.LabResults!).Tests).Name);
    }

    [Theory]
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Doctor, true)]
    [InlineData(UserRole.Diagnosis, true)]
    [InlineData(UserRole.Pharmacy, false)]
    [InlineData(UserRole.Reception, false)]
    public async Task Lab_results_are_not_for_the_pharmacy_counter(UserRole role, bool sees)
    {
        var record = await RecordAsync(role);
        Assert.Equal(sees, record.LabResults is not null);
        Assert.Empty(record.NotLoaded);
        Assert.NotNull(record.Visits);
    }

    [Fact]
    public async Task The_front_desk_sees_visits_and_bills_and_nothing_clinical()
    {
        var record = await RecordAsync(UserRole.Reception);

        Assert.Empty(record.NotLoaded);
        Same(await Opd().GetPatientHistoryAsync(_patient), record.Visits);
        Same(await Pharmacy().GetSalesByPatientAsync(_patient), record.Sales);
        Same(await Diagnostics().GetBillsByPatientAsync(_patient), record.DiagnosticBills);
        Assert.Null(record.Vaccinations);
        Assert.Null(record.Growth);
        Assert.Null(record.Stays);
        Assert.Null(record.LabResults);
    }

    [Fact]
    public void The_lab_results_address_is_refused_to_the_pharmacy_role()
    {
        var action = typeof(PatientsController).GetMethod(nameof(PatientsController.LabResults))!;
        var policy = Assert.Single(action.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()).Policy;
        Assert.Equal(TenantClaimTypes.LabResultsPolicy, policy);
    }

    [Fact]
    public async Task A_module_that_is_off_is_left_out_not_reported_as_a_failure()
    {
        await SetModulesAsync(on: false);
        var record = await RecordAsync();
        Assert.Null(record.Stays);
        Assert.Null(record.LabResults);
        Assert.Empty(record.NotLoaded);

        var refused = await Patients().LabResults(_patient, Lab(), Settings());
        Assert.IsType<ConflictObjectResult>(refused.Result);
    }

    [Fact]
    public async Task The_search_finds_whom_the_register_finds_with_only_what_a_row_shows()
    {
        foreach (var term in new[] { "meen", "9876500021", "S00002", "", "nobody" })
        {
            var full = await Opd().SearchPatientsAsync(term, 20);
            var rows = Body(await Patients().Lookup(term));
            Assert.Equal(full.Select(p => p.Id), rows.Select(p => p.Id));
            Same(full.Select(p => new { p.Id, p.PatientNo, p.Name, p.AgeText, p.Gender, p.Phone }), rows);
        }
        Assert.DoesNotContain("Temple", JsonSerializer.Serialize(Body(await Patients().Lookup("meen")), Json));
    }

    [Fact]
    public async Task One_patient_by_id_is_the_row_the_search_gave()
    {
        Same((await Opd().SearchPatientsAsync("S00001")).Single(), Body(await Patients().Get(_patient)));
        Assert.IsType<NotFoundResult>((await Patients().Get(Guid.NewGuid())).Result);
    }

    // ── Dentist, Pediatrics, OPD, Diagnostics ──────────────────────────────

    private async Task<DentalWorkspace> DentalAsync(Guid? t = null) => Body(await new DentalRecordsController(Records(t), _db.CreateFactory(t ?? _tenant))
        .Workspace(_patient, Dentist(t), Settings(t), NullLogger<DentalRecordsController>.Instance));

    [Fact]
    public async Task The_dentists_screen_gets_what_its_separate_calls_gave()
    {
        var old = new DentalRecordsController(Records(), _db.CreateFactory(_tenant));
        var w = await DentalAsync();
        Assert.Empty(w.NotLoaded);
        Assert.Single(w.Chart!);
        Same(await Dentist().GetCasesByPatientAsync(_patient), w.Cases);
        Same(await old.Chart(_patient), w.Chart);
        Same(Body(await old.MedicalHistory(_patient)), w.MedicalHistory);
        Assert.Equal("Sulpha", w.MedicalHistory!.Allergies);
        Same(old.MedicalConditions(), w.MedicalConditions);
        Same(await old.LabTests(_patient), w.LabTests);

        await SetModulesAsync(on: false);
        Assert.Null((await DentalAsync()).LabTests);
    }

    private async Task<PediatricWorkspace> ChildAsync(Guid? t = null) =>
        Body(await new PediatricsController(Pediatrics(t), new ProcedureBillsService(_db.CreateFactory(t ?? _tenant)), _db.CreateFactory(t ?? _tenant), Settings(t))
            .Workspace(_patient, NullLogger<PediatricsController>.Instance));

    [Fact]
    public async Task The_childs_screen_gets_what_its_separate_calls_gave()
    {
        var w = await ChildAsync();
        Assert.Empty(w.NotLoaded);
        Assert.Single(w.Growth!);
        Same(Body(await Patients().Get(_patient)), w.Patient);
        Same(await Pediatrics().GetGrowthHistoryAsync(_patient), w.Growth);
        Same(await Pediatrics().GetVaccinationHistoryAsync(_patient), w.Vaccinations);
        Same(await Pediatrics().GetImmunizationCardAsync(_patient), w.ImmunizationCard);
    }

    private async Task<OpdDay> DayAsync(Guid? t = null) =>
        Body(await new VisitsController(Opd(t)).Day(null, Pharmacy(t), NullLogger<VisitsController>.Instance));

    [Fact]
    public async Task The_queue_gets_its_day_in_one_answer()
    {
        var day = await DayAsync();
        Assert.Single(day.Visits!);
        Same(await Opd().GetVisitsAsync(DateTime.Today), day.Visits);
        Same(await Pharmacy().GetVisitBillsAsync(DateTime.Today), day.PharmacyBills);
    }

    [Theory]
    [InlineData(UserRole.Doctor, true)]
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Pharmacy, false)]
    [InlineData(UserRole.Diagnosis, false)]
    public async Task A_consultation_opens_with_the_visit_the_past_and_the_medicines(UserRole role, bool seesHistory)
    {
        var visit = (await Opd().GetVisitsAsync(DateTime.Today)).Single();
        var past = new ClinicalHistoryService(_db.CreateFactory(_tenant), new GynecologyService(_db.CreateFactory(_tenant), _clock), Settings());
        var log = NullLogger<VisitsController>.Instance;
        var open = Body(await As(new VisitsController(Opd()), role).Consultation(visit.Id, past, Pharmacy(), log));

        Assert.Empty(open.NotLoaded);
        Same(await Opd().GetVisitAsync(visit.Id), open.Visit);
        Same(await Pharmacy().GetCatalogueAsync(), open.Medicines);
        if (seesHistory) Same(await past.ForVisitAsync(visit.Id), open.History); else Assert.Null(open.History);

        Assert.IsType<NotFoundResult>((await As(new VisitsController(Opd()), role).Consultation(Guid.NewGuid(), past, Pharmacy(), log)).Result);
        var other = Guid.NewGuid();
        Assert.IsType<NotFoundResult>((await As(new VisitsController(Opd(other)), role).Consultation(visit.Id, past, Pharmacy(other), log)).Result);
    }

    private DiagnosticsController Desk(Guid? t = null) => new(Diagnostics(t), _db.CreateFactory(t ?? _tenant), Settings(t));

    [Fact]
    public async Task The_diagnostics_desk_gets_what_its_separate_calls_gave()
    {
        var log = NullLogger<DiagnosticsController>.Instance;
        var w = Body(await Desk().Workspace(log));
        Assert.Single(w.Bills!);
        Assert.Single(w.PendingVisits!);
        Same(Body(await Desk().Bills(null, null)), w.Bills);
        Same(Body(await Desk().PendingRequests(null)), w.PendingVisits);

        var view = Body(await Desk().FullBill(_bill, log));
        Assert.Empty(view.NotLoaded);
        Same(Body(await Desk().Bill(_bill)), view.Bill);
        Same(Body(await Desk().BillLab(_bill)), view.Lab);
        Assert.Equal(["ESR"], view.Lab!.Tests);
        Same(Body(await Patients().Get(_patient)), view.Patient);
        Assert.Null(view.Consultation);
        Assert.IsType<NotFoundResult>((await Desk().FullBill(Guid.NewGuid(), log)).Result);
    }

    // ── The pharmacy counter ───────────────────────────────────────────────

    /// <summary>What the counter used to do, one call at a time: PharmacyCounterPage.loadPrescription.</summary>
    private async Task<List<Guid>> OneAtATimeAsync(IEnumerable<(Guid? Id, string Name)> lines)
    {
        var wanted = new List<Guid>();
        void Add(Guid id) { if (!wanted.Contains(id)) wanted.Add(id); }
        foreach (var (id, name) in lines)
        {
            if (id is { } picked)
            {
                if (await Pharmacy().GetProductAsync(picked) is { } p) Add(p.Id);
                continue;
            }
            foreach (var term in new[] { name, name.Trim().Split(' ')[0] })
                if (term != "") foreach (var p in await Pharmacy().SearchProductsAsync(term, 10)) Add(p.Id);
        }
        return wanted;
    }

    [Fact]
    public async Task A_prescriptions_medicines_are_the_ones_found_one_at_a_time()
    {
        (Guid? Id, string Name)[] lines =
            [(null, "Dolo 650 mg"), (_paracetamol, "Paracetamol"), (Guid.NewGuid(), "Gone"), (null, "  "), (null, "dolo"), (_paracetamol, "again"), (null, "Nothing like it")];

        var found = await Pharmacy().MatchProductsAsync(lines);
        Assert.Equal(await OneAtATimeAsync(lines), found.Select(p => p.Id));
        Assert.Contains(_dolo650, found.Select(p => p.Id));
        Same(await Pharmacy().GetProductAsync(_paracetamol), found.Single(p => p.Id == _paracetamol));
    }

    [Fact]
    public async Task Stock_for_several_medicines_is_worked_out_as_for_each()
    {
        var controller = new PharmacyController(Pharmacy(), _db.CreateFactory(_tenant), Settings());
        AllocateRequest[] asks = [new(_paracetamol, 12), new(_dolo650, 100), new(Guid.NewGuid(), 5)];

        var one = new List<object?>();
        foreach (var ask in asks) one.Add(Assert.IsType<OkObjectResult>(await controller.Allocate(ask)).Value);
        Same(one, Assert.IsType<OkObjectResult>(await controller.AllocateMany([.. asks])).Value);
        Assert.IsType<BadRequestObjectResult>(await controller.AllocateMany([.. Enumerable.Repeat(asks[0], 201)]));
    }

    // ── The lists a screen opens with ──────────────────────────────────────

    private DentistController DentalDesk(Guid? t = null) => new(Dentist(t), Appointments(t),
        new ProcedureBillsService(_db.CreateFactory(t ?? _tenant)), _db.CreateFactory(t ?? _tenant));
    private PathologyLabController LabDesk(Guid? t = null) => new(
        new PathologyLabService(_db.CreateFactory(t ?? _tenant), _clock), _db.CreateFactory(t ?? _tenant), Settings(t));
    private AppointmentsService Appointments(Guid? t = null) => new(_db.CreateFactory(t ?? _tenant), Settings(t), _clock);
    private PharmacyController Counter(Guid? t = null) => new(Pharmacy(t), _db.CreateFactory(t ?? _tenant), Settings(t));

    /// <summary>One active and one retired row of each list, so a list that forgets which it wants shows.</summary>
    private async Task AddListsAsync()
    {
        await using var db = _db.CreateContext(_tenant);
        foreach (var active in new[] { true, false })
        {
            var n = active ? "Used" : "Retired";
            db.Procedures.Add(new Procedure { Name = n + " filling", Department = ProcedureDepartment.Dentist, Price = 100m, Active = active });
            db.Procedures.Add(new Procedure { Name = n + " nebulisation", Department = ProcedureDepartment.Pediatrics, Price = 100m, Active = active });
            db.DentalPackageMasters.Add(new DentalPackageMaster { Name = n + " package", PackagePrice = 100m, Active = active });
            db.DentalReplacementMasters.Add(new DentalReplacementMaster { Name = n + " crown", UnitCost = 100m, Active = active });
            db.AnesthesiaTypeMasters.Add(new AnesthesiaTypeMaster { Name = n + " local", DefaultCost = 100m, Active = active });
            db.LabReports.Add(new LabReport { Name = n + " report", Price = 100m, Active = active });
            db.LabPackageMasters.Add(new LabPackageMaster { Name = n + " lab package", PackagePrice = 100m, Active = active });
            db.DiagnosticTests.Add(new DiagnosticTest { Name = n + " test", Price = 100m, Active = active });
            db.HealthPackages.Add(new HealthPackage { Name = n + " health package", Price = 100m, Active = active });
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task The_lists_that_come_together_are_the_lists_asked_for_one_by_one()
    {
        await AddListsAsync();

        var dental = Body(await DentalDesk().Lists(NullLogger<DentistController>.Instance));
        Assert.Empty(dental.NotLoaded);
        Assert.Contains(dental.Procedures!, p => p.Name == "Used filling");
        Same(Body(await DentalDesk().Procedures(null)), dental.Procedures);
        Same(Body(await DentalDesk().Packages(null)), dental.Packages);
        Same(Body(await DentalDesk().Replacements(null)), dental.Replacements);
        Same(Body(await DentalDesk().AnesthesiaTypes()), dental.AnesthesiaTypes);

        var lab = Body(await LabDesk().Lists(NullLogger<PathologyLabController>.Instance));
        Assert.Contains(lab.Reports!, r => r.Name == "Used report");
        Same(Body(await LabDesk().Reports(null)), lab.Reports);
        Same(Body(await LabDesk().Packages(null)), lab.Packages);

        // The diagnostics master keeps its retired tests: that is where one is brought back.
        var desk = Body(await Desk().Lists(NullLogger<DiagnosticsController>.Instance));
        Assert.Contains(desk.Tests!, t => t.Name == "Retired test");
        Same(Body(await Desk().Tests("")), desk.Tests);
        Same(Body(await Desk().Packages()), desk.Packages);
    }

    [Fact]
    public async Task The_reminders_screen_gets_its_list_and_its_figures_together()
    {
        var controller = new AppointmentsController(Appointments(), Opd(), _db.CreateFactory(_tenant));
        var day = Body(await controller.ReminderDay(NullLogger<AppointmentsController>.Instance, 30));
        Assert.Empty(day.NotLoaded);
        Same(Body(await controller.Reminders(30)), day.Items);
        Same(Body(await controller.ReminderSummary()), day.Summary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_counter_is_offered_the_wards_only_where_medicines_go_on_the_ip_bill(bool linked)
    {
        await Settings().SaveGeneralAsync(new GeneralSettings { InpatientEnabled = true, IpLinkedBilling = linked });
        var day = Body(await Counter().Counter(Inpatient(), NullLogger<PharmacyController>.Instance));
        Assert.Empty(day.NotLoaded);
        Same(Body(await Counter().CounterVisits(null)), day.Visits);
        if (linked) Same(await Inpatient().SearchAsync(AdmissionStatus.Admitted, null, null, null), day.Admitted);
        else Assert.Null(day.Admitted);
    }

    // ── Another clinic ─────────────────────────────────────────────────────

    [Fact]
    public async Task Another_clinic_asking_for_the_same_ids_gets_nothing()
    {
        var other = Guid.NewGuid();
        await Settings(other).SaveGeneralAsync(new GeneralSettings
        {
            DiagnosticsEnabled = true, PathologyLabEnabled = true, PediatricsEnabled = true, DentistEnabled = true, InpatientEnabled = true,
        });

        Assert.IsType<NotFoundResult>((await Patients(t: other).Get(_patient)).Result);
        Assert.Empty(Body(await Patients(t: other).Lookup("meen")));
        Assert.Empty(Body(await Patients(t: other).LabResults(_patient, Lab(other), Settings(other))));
        Assert.IsType<NotFoundResult>((await Desk(other).FullBill(_bill, NullLogger<DiagnosticsController>.Instance)).Result);

        var record = await RecordAsync(t: other);
        Assert.Empty(record.Visits!); Assert.Empty(record.Sales!); Assert.Empty(record.DiagnosticBills!);
        Assert.Empty(record.Vaccinations!); Assert.Empty(record.Growth!); Assert.Empty(record.Stays!); Assert.Empty(record.LabResults!);

        var dental = await DentalAsync(other);
        Assert.Empty(dental.Cases!); Assert.Empty(dental.Chart!); Assert.Empty(dental.LabTests!); Assert.Null(dental.MedicalHistory);

        var child = await ChildAsync(other);
        Assert.Null(child.Patient); Assert.Empty(child.Growth!); Assert.Empty(child.Vaccinations!); Assert.Empty(child.ImmunizationCard!);

        await AddListsAsync();
        Assert.Empty(Body(await DentalDesk(other).Lists(NullLogger<DentistController>.Instance)).Procedures!);
        Assert.Empty(Body(await Desk(other).Lists(NullLogger<DiagnosticsController>.Instance)).Packages!);
        Assert.Empty(Body(await Counter(other).Counter(Inpatient(other), NullLogger<PharmacyController>.Instance)).Visits!);

        Assert.Empty((await DayAsync(other)).Visits!);
        var desk = Body(await Desk(other).Workspace(NullLogger<DiagnosticsController>.Instance));
        Assert.Empty(desk.Bills!); Assert.Empty(desk.PendingVisits!);
        Assert.Empty(await Pharmacy(other).MatchProductsAsync([(_paracetamol, "Paracetamol"), (null, "Dolo")]));
    }
}
