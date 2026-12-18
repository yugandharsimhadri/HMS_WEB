using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// Format B: the reference-laboratory sheet. Each test under its department
/// heading, the method under the analyte that has one, sub-headings where a
/// panel's analytes span categories, and an out-of-range value marked by
/// weight alone.
///
/// Nearly everything here is asserted against <see cref="LabReportFormatB.Blocks"/>
/// rather than the PDF, because that is where the decisions are made. The
/// handful of facts that only exist on paper - the weight, the page count -
/// are read back out of the document itself.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabReportFormatBTests
{
    private static readonly DateTime Printed = new(2026, 12, 11, 21, 21, 0);

    private sealed record Built(LabReportData Data, ClinicProfile Clinic);

    /// <param name="urineCategories">
    /// Gives the urine panel's analytes two different categories, the shape
    /// that earns sub-headings. Off, they all share one.
    /// </param>
    /// <param name="departments">
    /// What each test master names as its department. Null means neither
    /// names one, the shape a clinic is in before it edits them.
    /// </param>
    private static Built Sample(bool withMethods = true, bool urineCategories = true, bool allNormal = false,
                                (string Cbc, string Cue)? departments = null)
    {
        var cbcId = Guid.NewGuid();
        var cueId = Guid.NewGuid();
        var ids = new Dictionary<string, Guid>();
        Guid A(string name) => ids.TryGetValue(name, out var id) ? id : ids[name] = Guid.NewGuid();

        var order = new LabOrder
        {
            OrderNo = "LAB00002",
            OrderDate = Printed.AddHours(-4),
            PatientName = "MRS SANGEETA",
            PatientNo = "P00031",
            ReferredBy = "DR. VISHAL YADAV",
            CollectedOn = Printed.AddHours(-4),
            ReceivedOn = Printed.AddHours(-4),
            Status = LabOrderStatus.Verified,
        };

        LabOrderReport Report(Guid reportId, string name, DateTime created,
            params (string Analyte, string Value, string Units, string Range, LabResultFlag Flag)[] rows)
        {
            var report = new LabOrderReport { ReportId = reportId, ReportName = name, Amount = 400, CreatedAt = created };
            var entered = Printed.AddHours(-1);
            foreach (var (analyte, value, units, range, flag) in rows)
                report.Results.Add(new LabResult
                {
                    AnalyteId = A(analyte), AnalyteName = analyte, ResultValue = value, Units = units,
                    ReferenceRangeDisplay = range, Flag = allNormal ? LabResultFlag.Normal : flag,
                    EnteredOn = entered = entered.AddMinutes(1), VerifiedOn = Printed.AddMinutes(-5), VerifiedBy = "Lakshmi (Lab)",
                });
            return report;
        }

        order.Reports.Add(Report(cbcId, "Complete Blood Count - CBC", Printed,
            ("Hemoglobin", "7.7", "gm%", "Female :- 12-16", LabResultFlag.Low),
            ("RBC", "3.0", "millions/cumm", "3.5 - 5.5", LabResultFlag.Low),
            ("MCV", "86.9", "fl", "83.0-101.0", LabResultFlag.Normal)));

        order.Reports.Add(Report(cueId, "Complete Urine Examination (CUE)", Printed.AddMinutes(1),
            ("Colour", "YELLOW", "", "Pale Yellow", LabResultFlag.Normal),
            ("Appearance", "TURBID", "", "Clear", LabResultFlag.Abnormal),
            ("pH", "5.5", "", "5.0 - 6.5", LabResultFlag.Normal),
            ("Glucose", "Negative", "", "Negative", LabResultFlag.Normal)));

        var masterOrder = new Dictionary<(Guid, Guid), int>();
        foreach (var report in order.Reports)
        {
            var names = report.Results.OrderBy(r => r.EnteredOn).Select(r => r.AnalyteId!.Value).ToList();
            for (var i = 0; i < names.Count; i++) masterOrder[(report.ReportId!.Value, names[i])] = i;
        }

        var urinePhysical = urineCategories ? "Physical examination" : "Clinical pathology";
        var urineChemical = urineCategories ? "Chemical examination" : "Clinical pathology";

        var analytes = new Dictionary<Guid, LabAnalyteInfo>
        {
            [A("Hemoglobin")] = new("Haematology", withMethods ? "Cyanmethemoglobin" : null),
            [A("RBC")] = new("Haematology", null),
            [A("MCV")] = new("Haematology", null),
            [A("Colour")] = new(urinePhysical, null),
            [A("Appearance")] = new(urinePhysical, null),
            [A("pH")] = new(urineChemical, withMethods ? "Dipstick/Methyl Red" : null),
            [A("Glucose")] = new(urineChemical, withMethods ? "Dipstick/Glucose oxidase" : null),
        };

        var patient = new Patient { Name = "MRS SANGEETA", PatientNo = "P00031", Age = 30, Gender = Gender.Female };
        var categories = new Dictionary<Guid, string> { [cbcId] = "Hematology", [cueId] = "Urine" };
        var departmentsById = departments is { } d
            ? new Dictionary<Guid, string> { [cbcId] = d.Cbc, [cueId] = d.Cue }
            : [];
        var clinic = new ClinicProfile { Name = "Sunrise Clinic & Diagnostics", AddressLine = "MG Road", Phone = "0866 2412345" };

        return new Built(new LabReportData(order, patient, masterOrder, categories, analytes, departmentsById), clinic);
    }

    [Fact]
    public void Each_test_prints_under_the_department_its_master_names()
    {
        var blocks = LabReportFormatB.Blocks(Sample(departments: ("Hematology", "Clinical Pathology")).Data);

        Assert.Equal(["DEPARTMENT OF HEMATOLOGY", "DEPARTMENT OF CLINICAL PATHOLOGY"], blocks.Select(b => b.Department));
        Assert.Equal(["Complete Blood Count - CBC", "Complete Urine Examination (CUE)"], blocks.Select(b => b.TestName));
    }

    [Fact]
    public void A_test_with_no_department_falls_back_to_the_one_its_category_implies()
    {
        // This is what a clinic that has never opened the field gets. The
        // urine panel's category is "Urine", and "DEPARTMENT OF URINE" is
        // exactly the heading the department field exists to stop printing.
        var blocks = LabReportFormatB.Blocks(Sample().Data);

        Assert.Equal(["DEPARTMENT OF HEMATOLOGY", "DEPARTMENT OF CLINICAL PATHOLOGY"], blocks.Select(b => b.Department));
    }

    [Fact]
    public void A_department_on_the_master_beats_the_category()
    {
        // A lab that works urine in its own department says so once.
        var blocks = LabReportFormatB.Blocks(Sample(departments: ("Hematology", "Microbiology")).Data);

        Assert.Equal("DEPARTMENT OF MICROBIOLOGY", blocks.Last().Department);
    }

    [Fact]
    public void A_panel_with_neither_a_department_nor_a_category_still_gets_a_heading()
    {
        // "DEPARTMENT OF" followed by nothing reads as a fault on the page.
        Assert.Equal("DEPARTMENT OF PATHOLOGY", LabReportFormatB.Department(null));
        Assert.Equal("DEPARTMENT OF PATHOLOGY", LabReportFormatB.Department("   "));
        Assert.Equal("DEPARTMENT OF SEROLOGY", LabReportFormatB.Department("Serology"));
    }

    [Fact]
    public void Sub_headings_group_a_panel_whose_analytes_span_categories()
    {
        var urine = LabReportFormatB.Blocks(Sample().Data).Single(b => b.TestName.StartsWith("Complete Urine"));

        Assert.Equal(
            ["PHYSICAL EXAMINATION", "Colour", "Appearance", "CHEMICAL EXAMINATION", "pH", "Glucose"],
            urine.Rows.Select(r => r.Name));
        Assert.True(urine.Rows[0].IsHeading);
        Assert.True(urine.Rows[3].IsHeading);
        Assert.False(urine.Rows[1].IsHeading);
    }

    [Fact]
    public void A_panel_whose_analytes_share_one_category_prints_flat()
    {
        // Every analyte on a blood count is haematology, and a heading saying
        // so under a department heading already saying so is noise.
        var blocks = LabReportFormatB.Blocks(Sample().Data);
        var cbc = blocks.Single(b => b.TestName == "Complete Blood Count - CBC");

        Assert.Equal(["Hemoglobin", "RBC", "MCV"], cbc.Rows.Select(r => r.Name));
        Assert.DoesNotContain(cbc.Rows, r => r.IsHeading);

        // And the same holds for a panel that would otherwise be grouped.
        var urine = LabReportFormatB.Blocks(Sample(urineCategories: false).Data)
            .Single(b => b.TestName.StartsWith("Complete Urine"));
        Assert.DoesNotContain(urine.Rows, r => r.IsHeading);
    }

    [Fact]
    public void The_method_prints_under_the_analyte_that_has_one_and_nowhere_else()
    {
        var rows = LabReportFormatB.Blocks(Sample().Data).SelectMany(b => b.Rows).ToList();

        Assert.Equal("Cyanmethemoglobin", rows.Single(r => r.Name == "Hemoglobin").Method);
        Assert.Equal("Dipstick/Glucose oxidase", rows.Single(r => r.Name == "Glucose").Method);
        Assert.Null(rows.Single(r => r.Name == "RBC").Method);
    }

    [Fact]
    public void A_clinic_that_records_no_methods_prints_none()
    {
        var rows = LabReportFormatB.Blocks(Sample(withMethods: false).Data).SelectMany(b => b.Rows).ToList();

        Assert.All(rows, r => Assert.Null(r.Method));
    }

    [Fact]
    public void Abnormal_is_decided_exactly_as_format_A_decides_it()
    {
        // The two formats differ in how they say it, never in what they say.
        var data = Sample().Data;
        var fromA = LabReportDocument.Sections(data).SelectMany(s => s.Lines)
            .Where(l => l.Abnormal).Select(l => l.Test).OrderBy(t => t);
        var fromB = LabReportFormatB.Blocks(data).SelectMany(b => b.Rows)
            .Where(r => !r.IsHeading && r.Abnormal).Select(r => r.Name).OrderBy(t => t);

        Assert.Equal(["Appearance", "Hemoglobin", "RBC"], fromA);
        Assert.Equal(fromA, fromB);
    }

    [Fact]
    public void An_abnormal_value_is_marked_by_weight_and_nothing_else()
    {
        // Format A's language is a red H or L. Format B's is bold, which is
        // the only marking that survives the mono laser these are printed on.
        // Two font resources at the row size means some rows were set bold;
        // one means none were.
        var mixed = Sample();
        var normal = Sample(allNormal: true);

        var withAbnormal = LabReportFormatB.Generate(mixed.Data, mixed.Clinic, new DocumentTheme(), Printed);
        var withoutAbnormal = LabReportFormatB.Generate(normal.Data, normal.Clinic, new DocumentTheme(), Printed);

        Assert.True(PdfContent.FontsAtSize(withAbnormal, 8.2) > PdfContent.FontsAtSize(withoutAbnormal, 8.2),
            "a report carrying abnormal results should set them in a weight the all-normal one never uses");
    }

    [Fact]
    public void A_test_the_lab_could_not_report_still_reaches_the_page()
    {
        // The receipt lists every billed test, so a test missing from the
        // report reads as a lost page rather than as an unreported result.
        var built = Sample();
        built.Data.Order.Reports.Add(new LabOrderReport
        {
            ReportId = Guid.NewGuid(), ReportName = "Dengue NS1", Amount = 600,
            CreatedAt = Printed.AddMinutes(2), CancelledOn = Printed, CancelReason = "Sample haemolysed",
        });

        var omissions = LabReportDocument.NotReported(built.Data);

        Assert.Contains(omissions, o => o.Test == "Dengue NS1" && o.Reason == "Sample haemolysed");
        Assert.DoesNotContain(LabReportFormatB.Blocks(built.Data), b => b.TestName == "Dengue NS1");
    }

    [Fact]
    public void The_report_prints_with_the_header_on_and_off()
    {
        var (data, clinic) = Sample();
        var theme = new DocumentTheme();

        var on = LabReportFormatB.Generate(data, clinic, theme, Printed, letterhead: true);
        var off = LabReportFormatB.Generate(data, clinic, theme, Printed, letterhead: false);

        // The band is reserved either way, so neither spills onto a second page.
        Assert.Equal(1, PdfContent.PageCount(on));
        Assert.Equal(1, PdfContent.PageCount(off));
        Assert.NotEqual(on.Length, off.Length);
    }

    [Fact]
    public void A_free_text_result_with_no_master_analyte_still_prints()
    {
        // A dentist's or a counter's own line carries no AnalyteId, so the
        // category and method lookups find nothing. It is still a result.
        var built = Sample();
        var report = built.Data.Order.Reports.First();
        report.Results.Add(new LabResult
        {
            AnalyteId = null, AnalyteName = "Peripheral smear", ResultValue = "Normocytic",
            Units = "", ReferenceRangeDisplay = "", Flag = LabResultFlag.Normal, EnteredOn = Printed,
        });

        var rows = LabReportFormatB.Blocks(built.Data).SelectMany(b => b.Rows).ToList();
        var smear = rows.Single(r => r.Name == "Peripheral smear");

        Assert.Null(smear.Method);
        Assert.Equal("Normocytic", smear.Value);
    }
}
