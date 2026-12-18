using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// Settings > Document branding > Header. A clinic that feeds its own
/// pre-printed letterhead stationery through the printer turns this off, or
/// the identity prints twice; the space it occupied stays reserved so the
/// rest of the page lands where it always did.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public class DocumentLetterheadTests
{
    private static double Px(double px) => px * 0.75;

    private static ClinicProfile Clinic() => new()
    {
        Name = "Twinkle Children's Hospital",
        AddressLine = "12 MG Road, Chennai",
        Phone = "044-12345678"
    };

    private static Visit SampleVisit() => new()
    {
        VisitNo = "V00001",
        FeeReceiptNo = "RCP00001",
        ScheduledOn = new DateTime(2026, 8, 24, 10, 15, 0),
        FeePaidOn = new DateTime(2026, 8, 24, 10, 20, 0),
        Fee = 300m,
        FeePaymentMode = PaymentMode.Cash,
        Patient = new Patient { Name = "Aarav Rao", Age = 5, Gender = Gender.Male, PatientNo = "P00001" },
        Doctor = new Doctor { Name = "Dr. A. Kumar", Speciality = "Paediatrics", RegistrationNo = "TNMC/12345" }
    };

    /// <summary>A distinctive size, so finding it on the page can only be the
    /// clinic's name and nothing else that happens to share a size with it.</summary>
    private const double NameSize = 22;

    private static IReadOnlyList<double> ReceiptSizes(bool letterhead)
        => PdfContent.FontSizes(FeeReceiptDocument.Generate(
            SampleVisit(), Clinic(),
            new DocumentTheme { LetterheadNameSize = NameSize, PrintLetterhead = letterhead }));

    [Fact]
    public void A_clinic_that_never_touches_the_setting_keeps_its_letterhead()
    {
        Assert.True(new DocumentTheme().PrintLetterhead);
    }

    [Fact]
    public void With_the_header_on_the_clinic_name_prints()
    {
        PdfSizeAssert.Contains(Px(NameSize), ReceiptSizes(letterhead: true));
    }

    [Fact]
    public void With_the_header_off_the_clinic_name_does_not_print()
    {
        Assert.DoesNotContain(ReceiptSizes(letterhead: false), s => Math.Abs(s - Px(NameSize)) < 0.01);
    }

    /// <summary>
    /// The document's own title is not on the pre-printed stationery, so it
    /// keeps printing — a receipt with neither a letterhead nor the words
    /// "CASH RECEIPT" says nothing about what it is.
    /// </summary>
    [Fact]
    public void The_document_title_prints_either_way()
    {
        PdfSizeAssert.Contains(Px(8.6), ReceiptSizes(letterhead: true));
        PdfSizeAssert.Contains(Px(8.6), ReceiptSizes(letterhead: false));
    }

    [Fact]
    public void The_receipt_still_prints_its_body_with_the_header_off()
    {
        // Turning the letterhead off must cost the clinic its letterhead and
        // nothing else: the page is still a receipt.
        var off = ReceiptSizes(letterhead: false);

        Assert.NotEmpty(off);
        PdfSizeAssert.Contains(Px(10.4), off); // table row 8.4 + clinical 2
        PdfSizeAssert.Contains(Px(9.4), off);  // footer 7.4 + clinical 2
    }
}
