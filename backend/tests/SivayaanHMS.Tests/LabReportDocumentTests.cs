using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The lab report laid out like a reference lab's: abnormal results summarised
/// first, each report's analytes in its master's order with the abnormal ones
/// in their own column, no money on it - and the separate lab receipt that
/// carries the money instead.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabReportDocumentTests
{
    private static readonly DateTime Printed = new(2026, 12, 5, 10, 30, 0);

    private static (LabReportData Data, ClinicProfile Clinic) Sample(bool withSignatory = true)
    {
        var lipidId = Guid.NewGuid();
        var lftId = Guid.NewGuid();
        var cbcId = Guid.NewGuid();
        var analytes = new Dictionary<string, Guid>();
        Guid A(string name) => analytes.TryGetValue(name, out var id) ? id : analytes[name] = Guid.NewGuid();

        var order = new LabOrder
        {
            OrderNo = "LAB00042", OrderDate = Printed.AddHours(-3), PatientName = "Ravi Kumar", PatientNo = "P00017",
            ReferredBy = "Dr. Priya Nair", SpecimenId = "S-1042", CollectedOn = Printed.AddHours(-3), ReceivedOn = Printed.AddHours(-2),
            Status = LabOrderStatus.Verified, Remarks = "Patient fasting", TotalAmount = 1500, Discount = 100, FinalAmount = 1400,
        };

        LabOrderReport Report(Guid reportId, string name, DateTime created, params (string Analyte, string Value, string Units, string Range, LabResultFlag Flag)[] rows)
        {
            var report = new LabOrderReport { ReportId = reportId, ReportName = name, Amount = 500, CreatedAt = created };
            var entered = Printed.AddHours(-1);
            // Entered in reverse, so only the master order can put them right.
            foreach (var (analyte, value, units, range, flag) in rows.Reverse())
                report.Results.Add(new LabResult
                {
                    AnalyteId = A(analyte), AnalyteName = analyte, ResultValue = value, Units = units, ReferenceRangeDisplay = range,
                    Flag = flag, EnteredOn = entered = entered.AddMinutes(1), VerifiedOn = Printed.AddMinutes(-20), VerifiedBy = "Lakshmi (Lab)",
                });
            return report;
        }

        order.Reports.Add(Report(lipidId, "Lipid Profile", Printed.AddMinutes(2),
            ("Total Cholesterol", "158", "mg/dL", "< 200", LabResultFlag.Normal),
            ("Triglycerides", "256", "mg/dL", "< 150", LabResultFlag.High),
            ("HDL Cholesterol", "34", "mg/dL", "> 40", LabResultFlag.Low),
            ("LDL Cholesterol", "73", "mg/dL", "< 100", LabResultFlag.Normal),
            ("VLDL Cholesterol", "51", "mg/dL", "< 30", LabResultFlag.High)));
        order.Reports.Add(Report(lftId, "Liver Function Test (LFT)", Printed.AddMinutes(1),
            ("Bilirubin Total", "0.5", "mg/dL", "0.3 - 1.2", LabResultFlag.Normal),
            ("SGOT (AST)", "20", "U/L", "5 - 40", LabResultFlag.Normal),
            ("SGPT (ALT)", "31", "U/L", "5 - 40", LabResultFlag.Normal),
            ("Gamma GT (GGT)", "74", "U/L", "8 - 61", LabResultFlag.High),
            ("Albumin", "", "g/dL", "3.5 - 5.2", LabResultFlag.Normal)));
        order.Reports.Add(Report(cbcId, "Complete Blood Picture (CBC)", Printed,
            ("Hemoglobin", "14.2", "g/dL", "13 - 17", LabResultFlag.Normal),
            ("Total Leukocyte Count", "7800", "/cumm", "4000 - 11000", LabResultFlag.Normal),
            ("Platelet Count", "250000", "/cumm", "150000 - 410000", LabResultFlag.Normal)));
        order.Reports.First(r => r.ReportName == "Lipid Profile").Notes = "Triglycerides measured after 12 hours of fasting.";

        // The masters' order: the reverse of the order the results were entered in.
        var masterOrder = new Dictionary<(Guid, Guid), int>();
        foreach (var report in order.Reports)
        {
            var names = report.Results.OrderByDescending(r => r.EnteredOn).Select(r => r.AnalyteId!.Value).ToList();
            for (var i = 0; i < names.Count; i++) masterOrder[(report.ReportId!.Value, names[i])] = i;
        }

        var patient = new Patient { Name = "Ravi Kumar", PatientNo = "P00017", Age = 42, Gender = Gender.Male, Phone = "+91 98765 43210", Address = "12-3 MG Road, Vijayawada" };
        var categories = new Dictionary<Guid, string> { [lipidId] = "Biochemistry", [lftId] = "Biochemistry", [cbcId] = "Hematology" };

        var clinic = new ClinicProfile
        {
            Name = "Sunrise Clinic & Diagnostics", AddressLine = "MG Road", AddressLine2 = "Vijayawada 520010", Phone = "0866 2412345",
            LabSignatoryName = withSignatory ? "Dr. R. Rao" : "", LabSignatoryQualification = "MD (Pathology)", LabSignatoryDesignation = "Consultant Pathologist",
        };

        return (new LabReportData(order, patient, masterOrder, categories), clinic);
    }

    [Fact]
    public void Reports_print_in_the_order_booked_with_analytes_in_master_order_and_blanks_left_out()
    {
        var (data, _) = Sample();
        var sections = LabReportDocument.Sections(data);

        Assert.Equal(["Complete Blood Picture (CBC)", "Liver Function Test (LFT)", "Lipid Profile"], sections.Select(s => s.Title));
        Assert.Equal(["Total Cholesterol", "Triglycerides", "HDL Cholesterol", "LDL Cholesterol", "VLDL Cholesterol"],
            sections[2].Lines.Select(l => l.Test));
        Assert.DoesNotContain(sections[1].Lines, l => l.Test == "Albumin");
        Assert.Equal("Biochemistry", sections[1].Category);
        Assert.Equal("Triglycerides measured after 12 hours of fasting.", sections[2].Notes);
    }

    [Fact]
    public void The_summary_lists_every_abnormal_result_with_its_mark()
    {
        var (data, _) = Sample();
        var summary = LabReportDocument.AbnormalSummary(LabReportDocument.Sections(data));

        Assert.Equal(["Gamma GT (GGT) 74 H", "Triglycerides 256 H", "HDL Cholesterol 34 L", "VLDL Cholesterol 51 H"],
            summary.Select(l => $"{l.Test} {l.Value} {l.Mark}"));
        Assert.Equal("A", new LabReportLine("HBsAg", "Reactive", "", "Non-reactive", LabResultFlag.Abnormal).Mark);
    }

    [Fact]
    public void The_result_column_carries_the_value_whether_or_not_it_is_abnormal()
    {
        var sections = LabReportDocument.Sections(Sample().Data);
        var lipids = sections.First(s => s.Title == "Lipid Profile");

        var normal = lipids.Lines.First(l => l.Test == "Total Cholesterol");
        var high = lipids.Lines.First(l => l.Test == "Triglycerides");
        var low = lipids.Lines.First(l => l.Test == "HDL Cholesterol");

        // The column a clinician reads down is never blank. The flag column
        // carries the mark alone - it used to carry the value too, leaving
        // Result empty on exactly the rows that matter.
        Assert.Equal(("158", ""), LabReportDocument.Columns(normal));
        Assert.Equal(("256", "H"), LabReportDocument.Columns(high));
        Assert.Equal(("34", "L"), LabReportDocument.Columns(low));
        Assert.Equal(("Reactive", "A"),
            LabReportDocument.Columns(new LabReportLine("HBsAg", "Reactive", "", "Non-reactive", LabResultFlag.Abnormal)));

        Assert.All(sections.SelectMany(s => s.Lines),
            l => Assert.False(string.IsNullOrWhiteSpace(LabReportDocument.Columns(l).Result)));
    }

    [Fact]
    public void A_test_that_was_not_reported_is_listed_with_its_reason_rather_than_dropped()
    {
        var (data, _) = Sample();
        // The LFT's only abnormal analyte is cleared out, so the panel has nothing
        // to print at all - the lab could not run it.
        var lft = data.Order.Reports.First(r => r.ReportName == "Liver Function Test (LFT)");
        foreach (var result in lft.Results) result.ResultValue = "";
        lft.CancelledOn = Printed.AddHours(-1);
        lft.CancelledBy = "Lakshmi (Lab)";
        lft.CancelReason = "Sample haemolysed, could not be run";

        // It is gone from the result sections ...
        Assert.DoesNotContain(LabReportDocument.Sections(data), s => s.Title.StartsWith("Liver Function Test"));

        // ... and accounted for here instead, which is the whole point: the
        // receipt lists it, so the report may not simply be silent about it.
        var omitted = LabReportDocument.NotReported(data);
        var line = Assert.Single(omitted);
        Assert.Equal("Liver Function Test (LFT)", line.Test);
        Assert.Equal("Biochemistry", line.Category);
        Assert.Equal("Sample haemolysed, could not be run", line.Reason);
    }

    [Fact]
    public void A_test_left_silent_without_a_cancellation_is_still_accounted_for()
    {
        var (data, _) = Sample();
        var cbc = data.Order.Reports.First(r => r.ReportName == "Complete Blood Picture (CBC)");
        foreach (var result in cbc.Results) result.ResultValue = "";

        var line = Assert.Single(LabReportDocument.NotReported(data));
        Assert.Equal("Complete Blood Picture (CBC)", line.Test);
        Assert.Equal("Not reported", line.Reason);
    }

    [Fact]
    public void An_order_with_everything_reported_lists_nothing_as_not_reported()
    {
        var (data, _) = Sample();
        Assert.Empty(LabReportDocument.NotReported(data));
    }

    [Fact]
    public void The_report_renders_with_a_cancelled_test_on_it()
    {
        var (data, clinic) = Sample();
        var lft = data.Order.Reports.First(r => r.ReportName == "Liver Function Test (LFT)");
        foreach (var result in lft.Results) result.ResultValue = "";
        lft.CancelledOn = Printed.AddHours(-1);
        lft.CancelReason = "Sample haemolysed, could not be run";

        var pdf = LabReportDocument.Generate(data, clinic, new DocumentTheme(), Printed);
        Assert.Equal("%PDF"u8.ToArray(), pdf.Take(4).ToArray());
        Assert.True(pdf.Length > 2000, $"PDF suspiciously small: {pdf.Length} bytes.");
    }

    [Fact]
    public void The_report_and_the_receipt_render()
    {
        var (data, clinic) = Sample();
        var report = LabReportDocument.Generate(data, clinic, new DocumentTheme(), Printed);
        var unsigned = LabReportDocument.Generate(Sample(withSignatory: false).Data, Sample(withSignatory: false).Clinic, new DocumentTheme(), Printed);
        var receipt = LabReceiptDocument.Generate(data.Order, clinic, new DocumentTheme());

        foreach (var pdf in new[] { report, unsigned, receipt })
        {
            Assert.Equal("%PDF"u8.ToArray(), pdf.Take(4).ToArray());
            Assert.True(pdf.Length > 2000, $"PDF suspiciously small: {pdf.Length} bytes.");
        }

        // Set to a folder to look at the pages themselves.
        if (Environment.GetEnvironmentVariable("SIVAYAANHMS_SAMPLE_PDF_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllBytes(Path.Combine(dir, "lab-report-sample.pdf"), report);
            File.WriteAllBytes(Path.Combine(dir, "lab-receipt-sample.pdf"), receipt);
        }
    }

    [Fact]
    public void A_long_order_runs_onto_more_pages()
    {
        var (data, clinic) = Sample();
        for (var i = 0; i < 6; i++)
        {
            var report = new LabOrderReport { ReportName = $"Extra panel {i}", CreatedAt = Printed.AddMinutes(10 + i) };
            for (var k = 0; k < 12; k++)
                report.Results.Add(new LabResult { AnalyteName = $"Analyte {k}", ResultValue = "1.0", Units = "mg/dL", ReferenceRangeDisplay = "0 - 2", EnteredOn = Printed.AddSeconds(k) });
            data.Order.Reports.Add(report);
        }

        var pdf = LabReportDocument.Generate(data, clinic, new DocumentTheme(), Printed);
        Assert.Equal("%PDF"u8.ToArray(), pdf.Take(4).ToArray());

        if (Environment.GetEnvironmentVariable("SIVAYAANHMS_SAMPLE_PDF_DIR") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, "lab-report-long.pdf"), pdf);
    }
}
