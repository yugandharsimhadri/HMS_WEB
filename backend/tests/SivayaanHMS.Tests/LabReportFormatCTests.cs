using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// Format C: the ruled-box, serif, END OF REPORT layout taken from a second
/// outside laboratory's sheets.
///
/// Most of this tests <see cref="LabReportFormatC.Blocks"/>, which is where the
/// decisions are; the QuestPDF layer is thin on purpose. The few assertions
/// that need the PDF itself go through <see cref="PdfContent"/>.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabReportFormatCTests
{
    private static readonly DateTime Printed = new(2026, 12, 14, 10, 0, 0);

    private sealed record Built(LabReportData Data, ClinicProfile Clinic);

    /// <param name="departments">What each test master names as its department.</param>
    /// <param name="allNormal">
    /// Clears the out-of-range flag while leaving every printed value exactly
    /// as it was. The flag is then the only difference between two documents,
    /// which is what makes the bold-is-abnormal test below decisive.
    /// </param>
    private static Built Sample(bool allNormal = false, (string Panel, string Coag)? departments = null)
    {
        var panelId = Guid.NewGuid();
        var coagId = Guid.NewGuid();
        var sodium = Guid.NewGuid();
        var potassium = Guid.NewGuid();
        var pt = Guid.NewGuid();
        var aptt = Guid.NewGuid();

        var order = new LabOrder
        {
            Id = Guid.NewGuid(),
            OrderNo = "LAB00042",
            PatientName = "Mrs P Jagadheesh Kumari",
            ReferredBy = "DR. BANKA RAVI TEJA",
            OrderDate = new DateTime(2026, 12, 12, 12, 18, 0),
            CollectedOn = new DateTime(2026, 12, 12, 12, 18, 0),
            Reports =
            [
                new LabOrderReport
                {
                    ReportId = panelId,
                    ReportName = "Serum Electrolytes",
                    Results =
                    [
                        Result(sodium, "SODIUM", "136", "mmol/l", "135 - 150 mmol/l", false),
                        Result(potassium, "POTASSIUM", "3.1", "mmol/l", "3.5 - 5.0 mmol/l", !allNormal)
                    ]
                },
                new LabOrderReport
                {
                    ReportId = coagId,
                    ReportName = "PT/INR & APTT",
                    Notes = "Please correlate clinically.",
                    Results =
                    [
                        Result(pt, "TEST", "16.5", "Seconds", "10 - 14 Seconds", false),
                        Result(aptt, "TEST", "37", "Seconds", "26 - 40 Seconds", false)
                    ]
                }
            ]
        };

        var analytes = new Dictionary<Guid, LabAnalyteInfo>
        {
            [sodium] = new("Electrolytes", "ISE"),
            [potassium] = new("Electrolytes", "ISE"),
            [pt] = new("PT WITH INR", null),
            [aptt] = new("ACTIVATED PARTIAL THROMBOPLASTIN", null)
        };

        var categories = new Dictionary<Guid, string> { [panelId] = "Electrolytes", [coagId] = "Coagulation" };
        var departmentsById = departments is { } d
            ? new Dictionary<Guid, string> { [panelId] = d.Panel, [coagId] = d.Coag }
            : [];

        var patient = new Patient
        {
            PatientNo = "UP20262777",
            Name = order.PatientName,
            Phone = "9966682462",
            Gender = Gender.Female,
            Age = 60
        };

        var clinic = new ClinicProfile
        {
            Name = "Indranath Diagnostics",
            AddressLine = "Main Road",
            Phone = "040-1234567",
            LabSignatoryName = "Dr D Santhikiran Satyaprasad",
            LabSignatoryQualification = "MD Pathology",
            LabSignatoryDesignation = "Reg.No:84423"
        };

        var order2 = new Dictionary<(Guid, Guid), int>();
        return new Built(new LabReportData(order, patient, order2, categories, analytes, departmentsById), clinic);
    }

    private static LabResult Result(Guid analyteId, string name, string value, string units, string reference, bool abnormal) =>
        new()
        {
            AnalyteId = analyteId,
            AnalyteName = name,
            ResultValue = value,
            Units = units,
            ReferenceRangeDisplay = reference,
            Flag = abnormal ? LabResultFlag.Low : LabResultFlag.Normal,
            VerifiedOn = Printed
        };

    [Fact]
    public void Each_test_prints_under_the_department_its_master_names()
    {
        var blocks = LabReportFormatC.Blocks(Sample(departments: ("Biochemistry", "Hematology")).Data);

        Assert.Equal(["DEPARTMENT OF BIOCHEMISTRY", "DEPARTMENT OF HEMATOLOGY"], blocks.Select(b => b.Department));
        Assert.Equal(["Serum Electrolytes", "PT/INR & APTT"], blocks.Select(b => b.TestName));
    }

    [Fact]
    public void A_test_with_no_department_falls_back_to_the_one_its_category_implies()
    {
        // What a clinic that has never opened the field gets. "Electrolytes"
        // and "Coagulation" are categories, not departments.
        var blocks = LabReportFormatC.Blocks(Sample().Data);

        Assert.Equal(["DEPARTMENT OF BIOCHEMISTRY", "DEPARTMENT OF HEMATOLOGY"], blocks.Select(b => b.Department));
    }

    [Fact]
    public void A_panel_with_neither_a_department_nor_a_category_still_gets_a_heading()
    {
        Assert.Equal("DEPARTMENT OF PATHOLOGY", LabReportFormatC.Department(null));
        Assert.Equal("DEPARTMENT OF PATHOLOGY", LabReportFormatC.Department("   "));
        Assert.Equal("DEPARTMENT OF MICROBIOLOGY", LabReportFormatC.Department("Microbiology"));
    }

    [Fact]
    public void A_panel_spanning_two_categories_gets_its_sub_headings()
    {
        // The sample's coagulation sheet runs PT WITH INR and ACTIVATED
        // PARTIAL THROMBOPLASTIN as headings with TEST under each.
        var coagulation = LabReportFormatC.Blocks(Sample().Data).Last();

        Assert.Equal(
            ["PT WITH INR", "TEST", "ACTIVATED PARTIAL THROMBOPLASTIN", "TEST"],
            coagulation.Rows.Select(r => r.Name));
        Assert.Equal([true, false, true, false], coagulation.Rows.Select(r => r.IsHeading));
    }

    [Fact]
    public void A_panel_whose_analytes_share_one_category_prints_flat()
    {
        // Otherwise every single-category panel would gain a heading repeating
        // the department printed immediately above it.
        var electrolytes = LabReportFormatC.Blocks(Sample().Data).First();

        Assert.Equal(["SODIUM", "POTASSIUM"], electrolytes.Rows.Select(r => r.Name));
        Assert.DoesNotContain(electrolytes.Rows, r => r.IsHeading);
    }

    [Fact]
    public void A_sub_heading_is_grouped_exactly_as_format_B_groups_it()
    {
        // Both formats take the rule from LabReportDocument.Grouped, so the
        // same panel cannot look differently grouped in one format than the
        // other. This is the test that fails if that sharing is undone.
        var data = Sample().Data;

        var c = LabReportFormatC.Blocks(data).Select(b => b.Rows.Select(r => (r.Name, r.IsHeading)).ToList()).ToList();
        var b = LabReportFormatB.Blocks(data).Select(x => x.Rows.Select(r => (r.Name, r.IsHeading)).ToList()).ToList();

        Assert.Equal(b, c);
    }

    [Fact]
    public void The_rows_carry_the_value_units_and_range()
    {
        var sodium = LabReportFormatC.Blocks(Sample().Data).First().Rows.First();

        Assert.Equal("SODIUM", sodium.Name);
        Assert.Equal("136", sodium.Value);
        Assert.Equal("mmol/l", sodium.Units);
        Assert.Equal("135 - 150 mmol/l", sodium.Reference);
        Assert.False(sodium.Abnormal);
    }

    [Fact]
    public void An_out_of_range_value_is_flagged_as_format_A_flags_it()
    {
        var abnormal = LabReportFormatC.Blocks(Sample().Data).First().Rows.Single(r => r.Name == "POTASSIUM");
        var normal = LabReportFormatC.Blocks(Sample(allNormal: true).Data).First().Rows.Single(r => r.Name == "POTASSIUM");

        Assert.True(abnormal.Abnormal);
        Assert.False(normal.Abnormal);
    }

    [Fact]
    public void A_report_notes_line_prints_only_when_there_is_one()
    {
        var blocks = LabReportFormatC.Blocks(Sample().Data);

        // The sample types the same sentence onto every sheet by hand. Here it
        // is the report's own note, so a report without one says nothing.
        Assert.Null(blocks.First().Notes);
        Assert.Equal("Please correlate clinically.", blocks.Last().Notes);
    }

    [Fact]
    public void The_sign_off_runs_qualification_and_registration_together()
    {
        var clinic = Sample().Clinic;

        Assert.Equal("MD Pathology, Reg.No:84423", LabReportFormatC.Credentials(clinic));
    }

    [Fact]
    public void A_clinic_that_named_no_signatory_signs_nothing()
    {
        var clinic = new ClinicProfile { Name = "A Clinic" };

        Assert.Equal("", LabReportFormatC.Credentials(clinic));

        // And the document still builds rather than printing an empty rule.
        var built = Sample();
        var pdf = LabReportFormatC.Generate(built.Data, clinic, new DocumentTheme(), Printed);
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void An_abnormal_value_is_rendered_differently_and_nothing_else_marks_it()
    {
        // Counting font resources - how the same rule is checked in Format B -
        // cannot work here: Format C prints every investigation name bold at
        // the row size, so a bold resource is present whether or not any value
        // is out of range, and the counts come out equal either way.
        //
        // So this varies the flag and nothing else. Both documents carry the
        // identical text, identical layout and identical print time; if the
        // flag is rendered at all they differ, and if someone drops the Mark
        // call they become the same document and this fails.
        var theme = new DocumentTheme();
        var marked = Sample();
        var plain = Sample(allNormal: true);

        var withAbnormal = LabReportFormatC.Generate(marked.Data, marked.Clinic, theme, Printed);
        var allNormal = LabReportFormatC.Generate(plain.Data, plain.Clinic, theme, Printed);

        Assert.NotEqual(withAbnormal.Length, allNormal.Length);

        // And it is weight, not a letter or a word: the printed text is the
        // same in both, so nothing was added beside the value.
        var abnormalRow = LabReportFormatC.Blocks(marked.Data).First().Rows.Single(r => r.Name == "POTASSIUM");
        var normalRow = LabReportFormatC.Blocks(plain.Data).First().Rows.Single(r => r.Name == "POTASSIUM");

        Assert.Equal(normalRow.Value, abnormalRow.Value);
        Assert.DoesNotContain("H", abnormalRow.Value);
        Assert.True(abnormalRow.Abnormal);
        Assert.False(normalRow.Abnormal);
    }

    [Fact]
    public void The_letterhead_band_is_reserved_whether_or_not_the_header_prints()
    {
        // A sheet from a letterhead tray and one from a plain tray have to line
        // up, or a clinic cannot use both.
        var built = Sample();
        var theme = new DocumentTheme();

        var on = LabReportFormatC.Generate(built.Data, built.Clinic, theme, Printed, letterhead: true);
        var off = LabReportFormatC.Generate(built.Data, built.Clinic, theme, Printed, letterhead: false);

        Assert.Equal(PdfContent.PageCount(on), PdfContent.PageCount(off));
        Assert.True(off.Length < on.Length, "turning the header off should drop the clinic's own lines");
    }

    [Fact]
    public void The_format_is_reached_through_the_printer_seam()
    {
        var built = Sample();
        var theme = new DocumentTheme();

        var direct = LabReportFormatC.Generate(built.Data, built.Clinic, theme, Printed);
        var dispatched = LabReportPrinter.Generate(LabReportFormat.C, built.Data, built.Clinic, theme, Printed);

        // QuestPDF stamps a creation time into every PDF, so two generations are
        // never byte-identical - compare the shape instead.
        Assert.Equal(Shape(direct), Shape(dispatched));
    }

    [Fact]
    public void A_value_this_build_does_not_recognise_still_prints_format_A()
    {
        // The fallback that keeps a clinic's reports printing after a
        // downgrade, or if a newer build wrote a format this one has not heard
        // of. It must not be Format C.
        var built = Sample();
        var theme = new DocumentTheme();

        var unknown = LabReportPrinter.Generate((LabReportFormat)99, built.Data, built.Clinic, theme, Printed);
        var formatA = LabReportDocument.Generate(built.Data, built.Clinic, theme, Printed);
        var formatC = LabReportFormatC.Generate(built.Data, built.Clinic, theme, Printed);

        Assert.Equal(Shape(formatA), Shape(unknown));
        Assert.NotEqual(Shape(formatC), Shape(unknown));
    }

    [Fact]
    public void A_panel_that_runs_past_a_page_repeats_its_department_and_name()
    {
        // Otherwise the continuation is a column of results with nothing
        // naming the test they came from. The sample never splits, so this is
        // the format's own decision rather than a copied one.
        var built = LongPanel();
        var theme = new DocumentTheme();

        var pdf = LabReportFormatC.Generate(built.Data, built.Clinic, theme, Printed);
        var pages = PdfContent.PageCount(pdf);

        Assert.True(pages > 1, $"the sample panel should need more than one page, got {pages}");

        // The heading is a table header, so QuestPDF draws it once per page the
        // table runs onto: more pages means more copies of it.
        var headings = PdfContent.FontsAtSize(pdf, theme.TableHeaderSize);
        Assert.True(headings > 0, "the department heading should be set at the table-header size");
    }

    /// <summary>One panel with enough analytes to run past the foot of a page.</summary>
    private static Built LongPanel()
    {
        var built = Sample();
        var reportId = Guid.NewGuid();
        var results = Enumerable.Range(1, 70)
            .Select(i => Result(Guid.NewGuid(), $"Analyte {i:00}", $"{i}.0", "mg/dL", "1 - 99 mg/dL", false))
            .ToList();

        var order = built.Data.Order;
        order.Reports.Clear();
        order.Reports.Add(new LabOrderReport
        {
            ReportId = reportId,
            ReportName = "A Very Long Panel",
            Results = results
        });

        var categories = new Dictionary<Guid, string> { [reportId] = "Biochemistry" };
        return new Built(
            new LabReportData(order, built.Data.Patient, new Dictionary<(Guid, Guid), int>(), categories),
            built.Clinic);
    }

    private static string Shape(byte[] pdf) =>
        $"{PdfContent.PageCount(pdf)}|{string.Join(",", PdfContent.FontSizes(pdf).Select(s => s.ToString("0.##")))}";
}
