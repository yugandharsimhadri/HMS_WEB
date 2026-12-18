using System.Text.RegularExpressions;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Which code may touch which module's tables. Same program and same database, but each table has
/// one owner; anybody else goes through what that module offers (Data/Modules, or its service).
///
/// The lists of exceptions below are what is left to untangle. They may only get shorter: a new
/// use of somebody else's table fails here, and so does an exception nobody needs any more.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed partial class ModuleBoundaryTests
{
    private static readonly Dictionary<string, string[]> Tables = new()
    {
        ["Platform"] = ["Tenants", "Users", "PasswordResetCodes", "PasswordResetTransactions", "Settings", "Counters", "AuditLog"],
        // The Enterprise Admin watch, and the festive themes support schedules for clinics.
        ["Enterprise"] = ["EnterpriseSignIns", "EnterprisePresence", "EnterpriseIssues", "EnterpriseActivity", "FestiveThemes"],
        ["Registry"] = ["Patients", "Doctors", "DoctorSpecialities", "DoctorSpecialityAssignments"],
        ["FrontDesk"] = ["Visits", "PrescriptionItems", "VisitDiagnosticRequests", "Appointments", "ReminderLogs"],
        ["Pharmacy"] = ["Products", "Batches", "StockEntries", "StockEntryItems", "StockAdjustments", "Sales", "SaleItems",
            "H1Register", "ImportProfiles", "VendorProductCodes"],
        ["Investigations"] = ["DiagnosticTests", "DiagnosticBills", "DiagnosticBillItems", "HealthPackages", "HealthPackageTests",
            "LabAnalytes", "LabAnalyteReferenceRanges", "LabResultPhrases", "LabReportSummaries", "LabReports", "LabReportAnalytes",
            "LabPackageMasters", "LabPackageReports", "LabOrders", "LabOrderReports", "LabResults"],
        ["Procedures"] = ["Procedures", "ProcedureBills", "ProcedureBillItems"],
        ["Pediatrics"] = ["VaccineMasters", "VaccinationRecords", "GrowthMeasurements", "PediatricProfiles"],
        ["Gynecology"] = ["GynecProfiles", "Pregnancies", "AntenatalVisits"],
        ["Dentist"] = ["DentalCases", "DentalSittings", "DentalReplacementMasters", "DentalCaseReplacements", "DentalCaseProcedures",
            "AnesthesiaTypeMasters", "DentalPackageMasters", "DentalPackageItems", "DentalPayments", "DentalToothRecords",
            "PatientMedicalHistories", "DentalTreatmentPlans", "DentalTreatmentPlanItems", "DentalLabWorks", "DentalXrays", "DentalXrayImages"],
        ["Inpatient"] = ["RoomTypes", "Beds", "IpServices", "Admissions", "BedStays", "IpCharges", "IpPayments", "IpBills",
            "IpBillLines", "IpNotes", "DischargeSummaries"],
    };

    /// <summary>The module each file belongs to. "Everything" reads all of them and owns none.</summary>
    private static readonly Dictionary<string, string> Owners = new()
    {
        ["AuditLog"] = "Platform", ["AuthService"] = "Platform", ["PasswordResetFlow"] = "Platform", ["PasswordResetService"] = "Platform",
        ["SettingsCache"] = "Platform", ["SettingsService"] = "Platform", ["UserSeeder"] = "Platform", ["TenantsController"] = "Platform",
        ["UsersController"] = "Platform",
        ["EnterpriseWatch"] = "Enterprise", ["EnterpriseRollup"] = "Enterprise", ["FestiveThemeService"] = "Enterprise",
        ["PatientDirectory"] = "Registry", ["DoctorDirectory"] = "Registry", ["SpecialitySeeder"] = "Registry",
        ["PatientsController"] = "Registry", ["DoctorsController"] = "Registry",
        // The register and the queue are one service today; see the exceptions.
        ["OpdService"] = "FrontDesk", ["AppointmentsService"] = "FrontDesk", ["AppointmentBook"] = "FrontDesk",
        ["ClinicalHistoryService"] = "FrontDesk", ["WaitingDisplayService"] = "FrontDesk", ["AppointmentsController"] = "FrontDesk",
        ["PharmacyService"] = "Pharmacy", ["Stock"] = "Pharmacy", ["DataHealthService"] = "Pharmacy", ["PurchaseImportService"] = "Pharmacy",
        ["ImportProfileSeeder"] = "Pharmacy", ["ImportController"] = "Pharmacy", ["SharedMasterService"] = "Pharmacy",
        ["DiagnosticsService"] = "Investigations", ["DiagnosticsLabLink"] = "Investigations", ["DiagnosticTestSeeder"] = "Investigations",
        ["PathologyLabService"] = "Investigations", ["LabOrdering"] = "Investigations", ["LabResultsService"] = "Investigations",
        ["PackageCover"] = "Investigations", ["DiagnosticsController"] = "Investigations", ["PathologyLabController"] = "Investigations",
        ["ProcedureBillsService"] = "Procedures",
        ["PediatricsService"] = "Pediatrics", ["VaccineMasterSeeder"] = "Pediatrics", ["PediatricsController"] = "Pediatrics",
        ["GynecologyService"] = "Gynecology",
        ["DentistService"] = "Dentist", ["DentalRecordsService"] = "Dentist", ["DentistProcedureSeeder"] = "Dentist", ["DentistController"] = "Dentist",
        ["InpatientService"] = "Inpatient", ["IpLink"] = "Inpatient",
        ["PrintController"] = "Everything", ["ClinicDocuments"] = "Everything", ["PlatformController"] = "Everything",
        // The console's watch reads counts and dates from every module, and writes nothing.
        ["EnterpriseHealthService"] = "Everything",
        ["ConcessionLedger"] = "Everything", ["WhatsAppMessages"] = "Everything", ["WhatsAppReminders"] = "Everything",
        // A new clinic's starter rows, before anybody can sign in.
        ["TenantProvisioner"] = "Everything",
    };

    /// <summary>"File Table", and why. Reads unless it says otherwise.</summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["OpdService Patients"] = "Keeps the register as well as the queue: patient search, save and delete are still here. Writes.",
        ["OpdService Doctors"] = "The doctor list is still kept here, and booking numbers the doctor's tokens. Writes.",
        ["OpdService DoctorSpecialities"] = "Part of the doctor list above.",
        ["OpdService DoctorSpecialityAssignments"] = "Part of the doctor list above.",
        ["WaitingDisplayService Doctors"] = "The board lists every doctor sitting today, with their names, in one query.",
        ["WaitingDisplayService Settings"] = "Finds the clinic from a board's key, before there is a clinic to ask for its settings.",
        ["ClinicalHistoryService Patients"] = "Two fields for the banner.",
        ["AppointmentsService Patients"] = "Current names and phones for many appointments at once.",
        ["AppointmentsController DentalCases"] = "A check-in for an open dental case carries no consultation fee.",
        ["DataHealthService PrescriptionItems"] = "Whether a medicine was ever prescribed, before merging it away.",
        ["PharmacyService Visits"] = "The counter's list of today's patients with prescriptions, and the check that a bill's visit is the patient's.",
        ["DiagnosticsService Visits"] = "Visits whose tests are waiting to be billed, joined to the bills already made.",
        ["DiagnosticsLabLink Visits"] = "The visit's doctor, as who referred the tests.",
        ["PackageCover Visits"] = "Which visit used a package is recorded on the visit.",
        ["GynecologyService Patients"] = "Registers the baby with the birth, in one transaction. Writes.",
        ["PediatricsService Patients"] = "Every child with a date of birth, for the reminders.",
        ["PediatricsController Procedures"] = "The procedure list's screen; its bills go through ProcedureBillsService.",
        ["PediatricsController Products"] = "The vaccine's medicine and maker, copied onto the dose given.",
        ["PediatricsController Batches"] = "The batch number, copied onto the dose given.",
        ["DentistService Procedures"] = "The dentist's procedures are in the shared procedure list.",
        ["DentalRecordsService Procedures"] = "The dentist's procedures are in the shared procedure list.",
        ["DentistProcedureSeeder Procedures"] = "The dentist's starter procedures are in the shared procedure list. Writes.",
        ["DentalRecordsService LabOrders"] = "The dentist's Lab tests tab, its \"seen\" mark and the report of tests asked for. Writes ResultsSeenOn.",
        ["InpatientService Patients"] = "Admits the patient and follows a corrected age.",
        ["InpatientService Sales"] = "The running IP bill reads the counter bills put on it.",
        ["InpatientService DiagnosticBills"] = "The running IP bill reads the counter bills put on it.",
        ["InpatientService LabOrders"] = "The running IP bill reads the counter bills put on it.",
        ["InpatientService ProcedureBills"] = "The running IP bill reads the counter bills put on it.",
    };

    [Fact]
    public void Every_table_has_one_owner()
    {
        var sets = typeof(AppDbContext).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.Name.StartsWith("DbSet", StringComparison.Ordinal))
            .Select(p => p.Name).Order().ToList();
        var owned = Tables.Values.SelectMany(t => t).Order().ToList();
        Assert.Equal(sets, owned);
    }

    [Fact]
    public void Nobody_reaches_into_another_modules_tables_except_the_known_few()
    {
        var ownerOf = Tables.SelectMany(m => m.Value.Select(t => (Table: t, Module: m.Key))).ToDictionary(x => x.Table, x => x.Module);
        var problems = new List<string>();
        var used = new HashSet<string>();

        foreach (var (file, text) in Sources())
        {
            var tables = DbUse().Matches(text).Select(m => m.Groups[1].Value).Where(ownerOf.ContainsKey).Distinct().ToList();
            if (tables.Count == 0) continue;
            if (!Owners.TryGetValue(file, out var module))
            {
                problems.Add($"{file} reads {string.Join(", ", tables)}: say which module it belongs to (Owners).");
                continue;
            }
            if (module == "Everything") continue;
            foreach (var table in tables.Where(t => ownerOf[t] != module))
            {
                var key = $"{file} {table}";
                used.Add(key);
                if (!Exceptions.ContainsKey(key))
                    problems.Add($"{file} ({module}) uses {table}, which belongs to {ownerOf[table]}. Ask that module instead.");
            }
        }

        problems.AddRange(Exceptions.Keys.Where(k => !used.Contains(k)).Select(k => $"\"{k}\" is no longer needed: take it off the list."));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_reporting_side_never_writes()
    {
        var writers = Sources()
            .Where(s => s.File is "PrintController" or "ClinicDocuments" or "ConcessionLedger" or "ReportsController" or "DashboardController"
                or "EnterpriseHealthService")
            .Where(s => s.Text.Contains("SaveChanges", StringComparison.Ordinal))
            .Select(s => s.File);
        Assert.Empty(writers);
    }

    [GeneratedRegex(@"\b(?:db|context)\.(\w+)\b")]
    private static partial Regex DbUse();

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex CommentLine();

    private static IEnumerable<(string File, string Text)> Sources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "SivayaanHMS.Data"))) dir = dir.Parent;
        Assert.NotNull(dir);

        var separator = Path.DirectorySeparatorChar;
        return new[] { "SivayaanHMS.Data", "SivayaanHMS.Api" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(dir.FullName, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}")
                     && !f.Contains($"{separator}Migrations{separator}") && !f.EndsWith("AppDbContext.cs", StringComparison.Ordinal))
            .Select(f => (Path.GetFileNameWithoutExtension(f), CommentLine().Replace(File.ReadAllText(f), "")))
            .ToList();
    }
}
