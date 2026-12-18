using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The doctor's case notes on paper: OPD case notes on the prescription, the IP
/// progress notes sheet, the dental case sheet, and the notes on the antenatal card.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class CaseNotesPrintTests
{
    private static readonly ClinicProfile Clinic = new() { Name = "Sunrise Clinic", AddressLine = "MG Road", Phone = "0866 2412345" };
    private static readonly Patient Patient = new() { Name = "Ravi Kumar", PatientNo = "P00017", Age = 42, Gender = Gender.Male, Phone = "9876543210" };
    private static readonly Doctor Doctor = new() { Name = "Dr. Priya Nair", RegistrationNo = "AP-1234", Speciality = "General Physician" };

    private static void Valid(byte[] pdf, string name)
    {
        Assert.Equal("%PDF"u8.ToArray(), pdf.Take(4).ToArray());
        Assert.True(pdf.Length > 1500, $"{name} suspiciously small: {pdf.Length} bytes.");
        if (Environment.GetEnvironmentVariable("SIVAYAANHMS_SAMPLE_PDF_DIR") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, name), pdf);
    }

    [Fact]
    public void The_prescription_prints_the_case_notes()
    {
        var visit = new Visit
        {
            VisitNo = "V00001", TokenNo = 1, ScheduledOn = DateTime.Today.AddHours(10), Patient = Patient, Doctor = Doctor,
            Complaint = "Fever for three days", Diagnosis = "Viral fever",
            CaseNotes = "Throat congested. Chest clear. No rash.\nAdvised CBC if fever persists beyond 5 days.",
            Notes = "Plenty of fluids.",
        };
        Valid(PrescriptionDocument.Generate(visit, Clinic, new DocumentTheme()), "case-notes-prescription.pdf");
    }

    [Fact]
    public void The_ip_case_notes_sheet_prints_every_note_in_order()
    {
        var admission = new Admission
        {
            IpNo = "IP00007", Patient = Patient, Doctor = Doctor, AdmittedOn = DateTime.Today.AddDays(-2).AddHours(9),
            Reason = "Dengue with low platelets", Bed = new Bed { BedNo = "G-1", Ward = "General" },
        };
        var notes = new List<IpNote>
        {
            new() { WrittenOn = DateTime.Today.AddHours(8), Author = "Dr. Priya Nair", Text = "Platelets 62,000. Afebrile since night.", TemperatureF = 98.6m, Pulse = 84, BloodPressure = "110/70" },
            new() { WrittenOn = DateTime.Today.AddDays(-2).AddHours(10), Author = "Dr. Priya Nair", Text = "Admitted. IV fluids started.\nCBC 6-hourly.", TemperatureF = 102.4m, Spo2 = 97 },
        };
        Valid(IpDocuments.CaseNotes(admission, notes, Clinic, new DocumentTheme()), "case-notes-ip.pdf");
        Valid(IpDocuments.CaseNotes(admission, [], Clinic, new DocumentTheme()), "case-notes-ip-empty.pdf");
    }

    [Fact]
    public void The_dental_case_sheet_prints_notes_sittings_and_money()
    {
        var dentalCase = new DentalCase
        {
            PatientName = "Ravi Kumar", ProcedureName = "Root canal", ToothNumber = "36", BaseCost = 5000m,
            StartedOn = DateTime.Today.AddDays(-10), Status = DentalCaseStatus.InProgress,
            Notes = "Deep caries 36 with periapical lesion. Plan RCT and crown.", Concession = 500m, ConcessionReason = "Senior citizen",
        };
        dentalCase.Sittings.Add(new DentalSitting { SittingNumber = 1, SittingDate = DateTime.Today.AddDays(-10), WorkDone = "Access opening, pulp extirpation", AnesthesiaTypeName = "Local", AnesthesiaCost = 200m, NextSittingOn = DateTime.Today.AddDays(-3) });
        dentalCase.Sittings.Add(new DentalSitting { SittingNumber = 2, SittingDate = DateTime.Today.AddDays(-3), WorkDone = "Cleaning and shaping, obturation" });
        dentalCase.Replacements.Add(new DentalCaseReplacement { Name = "PFM crown", UnitCost = 3500m, Quantity = 1, Amount = 3500m });
        dentalCase.Payments.Add(new DentalPayment { Amount = 4000m });

        Assert.Equal(8700m, dentalCase.GrossCost);
        Assert.Equal(8200m, dentalCase.TotalCost);
        Valid(DentalCaseSheetDocument.Generate(dentalCase, Patient, "Dr. Priya Nair", Clinic, new DocumentTheme()), "case-sheet-dental.pdf");

        // With the lab tests ordered on the case: checked results print with their range and
        // flag; tests still at the lab print where they have got to.
        var ready = new LabOrder { OrderDate = DateTime.Today.AddDays(-9), Status = LabOrderStatus.Verified };
        var sugar = new LabOrderReport { ReportName = "Random Blood Sugar" };
        sugar.Results.Add(new LabResult { AnalyteName = "Random Blood Sugar", ResultValue = "186", Units = "mg/dL", ReferenceRangeDisplay = "70 - 140", Flag = LabResultFlag.High });
        var pt = new LabOrderReport { ReportName = "Prothrombin Time (PT/INR)" };
        pt.Results.Add(new LabResult { AnalyteName = "INR", ResultValue = "1.1", ReferenceRangeDisplay = "0.8 - 1.2" });
        ready.Reports.Add(sugar);
        ready.Reports.Add(pt);
        var waiting = new LabOrder { OrderDate = DateTime.Today, Status = LabOrderStatus.SampleCollected };
        waiting.Reports.Add(new LabOrderReport { ReportName = "HbA1c" });
        Valid(DentalCaseSheetDocument.Generate(dentalCase, Patient, "Dr. Priya Nair", Clinic, new DocumentTheme(), [ready, waiting]),
            "case-sheet-dental-lab.pdf");
    }
}
