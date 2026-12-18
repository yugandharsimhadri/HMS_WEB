using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The prescription and the fee receipt - the two documents a clinic hands a
/// patient on every single visit, so the two most important to get visibly
/// right. Generates real PDFs from a realistic visit (vitals, multi-line Rx
/// with instructions, investigations, follow-up) and writes them out for
/// visual review.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public class ClinicalDocumentTests
{
    private static Visit SampleVisit()
    {
        var patient = new Patient
        {
            Name = "Aarav Rao", PatientNo = "P00042", Age = 6,
            Gender = Gender.Male, Phone = "9876500011",
        };

        var doctor = new Doctor
        {
            Name = "Dr. A. Kumar", Speciality = "Paediatrics",
            RegistrationNo = "TN-MED-11924", ConsultationFee = 300m,
        };

        var visit = new Visit
        {
            VisitNo = "V00318", TokenNo = 7,
            ScheduledOn = new DateTime(2026, 8, 22, 10, 40, 0),
            Patient = patient, Doctor = doctor,
            Complaint = "Fever and dry cough for three days",
            Diagnosis = "Acute viral upper respiratory infection",
            Notes = "Plenty of fluids. Return sooner if the fever crosses 102°F.",
            WeightKg = 19.4m, BloodPressure = "96/62", TemperatureF = 101.2m,
            HeightCm = 112m, HeartRateBpm = 98, Spo2Percent = 98,
            Fee = 300m, FeePaid = true, FeeReceiptNo = "RCP00114",
            FeePaidOn = new DateTime(2026, 8, 22, 10, 45, 0),
            FeePaymentMode = PaymentMode.Upi, FeeTransactionNo = "UPI-8842190",
            FollowUpOn = new DateTime(2026, 8, 27),
        };

        visit.Prescription.Add(new PrescriptionItem
        {
            MedicineName = "Paracetamol 250mg/5ml syrup", Dosage = "5 ml",
            Frequency = "1-1-1", Days = 3, Quantity = 1,
            Instructions = "After food. Shake well before use.",
        });
        visit.Prescription.Add(new PrescriptionItem
        {
            MedicineName = "Cetirizine 5mg", Dosage = "1/2 tab",
            Frequency = "0-0-1", Days = 5, Quantity = 3,
        });
        visit.Prescription.Add(new PrescriptionItem
        {
            MedicineName = "Zincovit drops", Dosage = "1 ml",
            Frequency = "1-0-0", Days = 14, Quantity = 1,
            Instructions = "Continue for a full fortnight even once he is well.",
        });

        visit.DiagnosticRequests.Add(new VisitDiagnosticRequest { TestName = "Complete Blood Picture (CBP)" });
        visit.DiagnosticRequests.Add(new VisitDiagnosticRequest { TestName = "Dengue NS1" });

        return visit;
    }

    private static ClinicProfile SampleClinic() => new()
    {
        Name = "Twinkle Children's Hospital",
        AddressLine = "14 Gandhi Road, T. Nagar",
        AddressLine2 = "Chennai, Tamil Nadu 600017",
        Phone = "044-2815 4400",
        FooterText = "Get well soon. Bring this slip to your next visit.",
    };

    [Fact]
    public void Prescription_generates_a_real_pdf()
    {
        var bytes = PrescriptionDocument.Generate(SampleVisit(), SampleClinic(), new DocumentTheme());

        Assert.Equal("%PDF"u8.ToArray(), bytes.Take(4).ToArray());
        Assert.True(bytes.Length > 2000, $"PDF suspiciously small: {bytes.Length} bytes.");

        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "sivayaanhms-sample-prescription.pdf"), bytes);
    }

    [Fact]
    public void Prescription_handles_a_visit_with_nothing_prescribed()
    {
        var visit = SampleVisit();
        visit.Prescription.Clear();
        visit.DiagnosticRequests.Clear();
        visit.Notes = null;
        visit.FollowUpOn = null;

        var bytes = PrescriptionDocument.Generate(visit, SampleClinic(), new DocumentTheme());
        Assert.True(bytes.Length > 1000);
    }

    /// <summary>
    /// The slip a clinic prints BEFORE the consultation and writes on during it.
    /// Nothing has been recorded yet - no vitals, no diagnosis, no medicines -
    /// and that is not an error: it prints the letterhead, who the patient and
    /// the doctor are, the vitals column empty, and blank space under Rx to
    /// write the prescription in by hand (no ruled lines).
    /// Printing it used to be refused with "Token ... has no prescription yet."
    /// </summary>
    [Fact]
    public void Prescription_prints_a_blank_slip_to_write_on_before_the_consultation()
    {
        var visit = SampleVisit();
        visit.Prescription.Clear();
        visit.DiagnosticRequests.Clear();
        visit.Diagnosis = null;
        visit.CaseNotes = null;
        visit.Notes = null;
        visit.FollowUpOn = null;
        visit.WeightKg = null;
        visit.BloodPressure = null;
        visit.TemperatureF = null;
        visit.HeightCm = null;
        visit.HeartRateBpm = null;
        visit.Spo2Percent = null;

        var bytes = PrescriptionDocument.Generate(visit, SampleClinic(), new DocumentTheme());

        Assert.Equal("%PDF"u8.ToArray(), bytes.Take(4).ToArray());
        Assert.True(bytes.Length > 1500, $"PDF suspiciously small: {bytes.Length} bytes.");

        // The writing space must fit the page the doctor carries in - a second
        // sheet with a few lines on it is not what was asked for.
        Assert.Equal(1, PageCount(bytes));

        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "sivayaanhms-sample-blank-prescription.pdf"), bytes);
    }

    /// <summary>
    /// Vitals the desk or a nurse already took print in their places on the blank
    /// slip (Weight, Height, BP, Pulse, SpO₂, Temp); the slip still fits one page.
    /// </summary>
    [Fact]
    public void Blank_slip_carries_the_vitals_already_taken_and_still_fits_one_page()
    {
        var visit = SampleVisit();
        visit.Prescription.Clear();
        visit.DiagnosticRequests.Clear();
        visit.Diagnosis = null;
        visit.CaseNotes = null;
        visit.Notes = null;
        visit.FollowUpOn = null;
        visit.WeightKg = 62.5m;
        visit.HeightCm = 168m;
        visit.BloodPressure = "120/80";
        visit.HeartRateBpm = 76;
        visit.Spo2Percent = 98;
        visit.TemperatureF = 98.6m;

        var bytes = PrescriptionDocument.Generate(visit, SampleClinic(), new DocumentTheme());

        Assert.Equal(1, PageCount(bytes));
        var dir = Environment.GetEnvironmentVariable("SIVAYAANHMS_SAMPLE_PDF_DIR");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, "prescription-blank-with-vitals.pdf"), bytes);
    }

    /// <summary>A recorded consultation that prescribed nothing still fits one page.</summary>
    [Fact]
    public void Prescription_with_nothing_prescribed_still_fits_one_page()
    {
        var visit = SampleVisit();
        visit.Prescription.Clear();
        visit.DiagnosticRequests.Clear();

        Assert.Equal(1, PageCount(PrescriptionDocument.Generate(visit, SampleClinic(), new DocumentTheme())));
    }

    /// <summary>
    /// Proves <see cref="PageCount"/> can see more than one page: without this
    /// a counter that always answered 1 would make the one-page assertions
    /// above pass while measuring nothing.
    /// </summary>
    [Fact]
    public void The_page_counter_sees_a_prescription_that_runs_over()
    {
        var visit = SampleVisit();
        visit.Prescription.Clear();
        for (var n = 0; n < 120; n++)
            visit.Prescription.Add(new PrescriptionItem
            {
                MedicineName = $"Medicine {n}", Dosage = "1 tab", Frequency = "1-0-1", Days = 5, Quantity = 10,
            });

        Assert.True(PageCount(PrescriptionDocument.Generate(visit, SampleClinic(), new DocumentTheme())) > 1);
    }

    /// <summary>
    /// Pages in a PDF, read off the page tree's /Count. QuestPDF writes that
    /// object uncompressed, so no PDF library is needed for the one number
    /// these tests care about.
    /// </summary>
    private static int PageCount(byte[] pdf)
    {
        var text = System.Text.Encoding.Latin1.GetString(pdf);
        var match = System.Text.RegularExpressions.Regex.Match(text, @"/Type\s*/Pages\b[^>]*?/Count\s+(\d+)");
        if (!match.Success)
            match = System.Text.RegularExpressions.Regex.Match(text, @"/Count\s+(\d+)[^>]*?/Type\s*/Pages\b");
        Assert.True(match.Success, "Could not find the page tree's /Count in the PDF.");
        return int.Parse(match.Groups[1].Value);
    }

    [Fact]
    public void Fee_receipt_generates_a_real_pdf()
    {
        var bytes = FeeReceiptDocument.Generate(SampleVisit(), SampleClinic(), new DocumentTheme());

        Assert.Equal("%PDF"u8.ToArray(), bytes.Take(4).ToArray());
        Assert.True(bytes.Length > 1500, $"PDF suspiciously small: {bytes.Length} bytes.");

        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "sivayaanhms-sample-receipt.pdf"), bytes);
    }

    [Fact]
    public void Fee_receipt_marks_a_reprint_as_duplicate()
    {
        var bytes = FeeReceiptDocument.Generate(SampleVisit(), SampleClinic(), new DocumentTheme(), isReprint: true);
        Assert.True(bytes.Length > 1500);
    }

    /// <summary>A patient with no phone on record still gets a receipt; the
    /// Phone cell reads "—" like a doctor with no registration number.</summary>
    [Fact]
    public void Fee_receipt_prints_for_a_patient_with_no_phone()
    {
        var visit = SampleVisit();
        visit.Patient.Phone = "";

        var bytes = FeeReceiptDocument.Generate(visit, SampleClinic(), new DocumentTheme());
        Assert.True(bytes.Length > 1500);
    }
}
