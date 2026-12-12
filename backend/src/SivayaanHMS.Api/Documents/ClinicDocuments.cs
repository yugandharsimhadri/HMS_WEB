using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Api.Documents;

/// <summary>The documents a clinic hands a patient that can also go to them on WhatsApp.</summary>
public enum ClinicDocumentKind
{
    Prescription,
    OpdReceipt,
    PharmacyBill,
    DiagnosticBill,
    ProcedureBill,
    DentalReceipt,
    IpBill,
    IpReceipt,
}

/// <param name="PatientId">Whose document it is; null for a walk-in pharmacy sale with no patient record.</param>
public sealed record RenderedDocument(byte[] Pdf, string FileName, Guid? PatientId)
{
    /// <summary>The bill or receipt number, its date and the amount, for the WhatsApp
    /// bill template. For a prescription: the visit's date and the doctor.</summary>
    public string? Number { get; init; }
    public DateTime? Date { get; init; }
    public decimal? Amount { get; init; }
    public string? DoctorName { get; init; }

    /// <summary>A pharmacy bill: sent in the pharmacy's name and phone rather than the clinic's.</summary>
    public bool FromPharmacy { get; init; }
}

/// <summary>
/// Builds a bill, receipt or prescription PDF from what was saved. One place,
/// so the copy printed at the counter and the copy sent on WhatsApp are the
/// same document. Null when the record does not exist (in this clinic);
/// <see cref="InvalidOperationException"/>, worded for the screen, when it
/// exists but has nothing to print yet.
/// </summary>
public sealed class ClinicDocuments(
    OpdService opd, PharmacyService pharmacy, SettingsService settings,
    DiagnosticsService diagnostics, ProcedureBillsService procedureBills,
    DentistService dentist, InpatientService ip,
    IDbContextFactory<AppDbContext> factory)
{
    public static bool IsPrescription(ClinicDocumentKind kind) => kind == ClinicDocumentKind.Prescription;

    /// <param name="id">The visit, sale, bill, dental payment, admission or IP payment, by kind.</param>
    /// <param name="reprint">Stamp it DUPLICATE where that document has one.</param>
    public async Task<RenderedDocument?> RenderAsync(ClinicDocumentKind kind, Guid id, bool reprint = false)
    {
        var theme = await settings.GetDocumentThemeAsync();

        switch (kind)
        {
            case ClinicDocumentKind.Prescription:
            {
                var visit = await opd.GetVisitAsync(id);
                if (visit is null) return null;
                // No guard on an empty prescription. A clinic prints this slip
                // BEFORE the consultation and writes on it during: the doctor
                // carries paper into the room, not a screen. An empty Rx area is
                // therefore a blank form to fill in, not an error - see
                // PrescriptionDocument, which rules lines to write on.
                return new(PrescriptionDocument.Generate(visit, await settings.GetClinicAsync(), theme),
                    $"prescription-{visit.VisitNo}.pdf", visit.PatientId)
                    { Number = visit.VisitNo, Date = visit.ScheduledOn, DoctorName = visit.Doctor?.Name };
            }

            case ClinicDocumentKind.OpdReceipt:
            {
                var visit = await opd.GetVisitAsync(id);
                if (visit is null) return null;
                // A review takes no money and gets no receipt number, but it still gets
                // paper: the slip names the doctor, the token and the receipt the fee
                // was actually paid on. A review is never stamped DUPLICATE.
                if (!visit.FeeSettled)
                    throw new InvalidOperationException($"Token {visit.TokenCode} has not paid yet — there is no receipt to print.");
                SivayaanHMS.Core.PackageConsultationCover? packageBill = null;
                if (visit.PackageBillId is { } billId)
                {
                    await using var db = await factory.CreateDbContextAsync();
                    packageBill = await db.DiagnosticBills.AsNoTracking().Where(b => b.Id == billId)
                        .Select(b => new SivayaanHMS.Core.PackageConsultationCover(b.Id, false, b.BillNo, b.PackageName ?? "Health package", b.BillDate, b.PackageValidUntil))
                        .FirstOrDefaultAsync();
                }
                else if (visit.PackageLabOrderId is { } orderId)
                {
                    await using var db = await factory.CreateDbContextAsync();
                    packageBill = await db.LabOrders.AsNoTracking().Where(o => o.Id == orderId)
                        .Select(o => new SivayaanHMS.Core.PackageConsultationCover(o.Id, true, o.OrderNo, o.PackageName ?? "Lab package", o.OrderDate, o.PackageValidUntil))
                        .FirstOrDefaultAsync();
                }
                return new(FeeReceiptDocument.Generate(visit, await settings.GetClinicAsync(), theme, reprint && visit.FeePaid, packageBill),
                    visit.FeePaid ? $"receipt-{visit.FeeReceiptNo}.pdf" : $"visit-slip-{visit.VisitNo}.pdf", visit.PatientId)
                    {
                        Number = visit.FeePaid ? visit.FeeReceiptNo : visit.VisitNo,
                        Date = visit.FeePaidOn ?? visit.ScheduledOn,
                        Amount = visit.FeePaid ? visit.FeeNet : 0m,
                        DoctorName = visit.Doctor?.Name,
                    };
            }

            case ClinicDocumentKind.PharmacyBill:
            {
                var sale = await pharmacy.GetSaleAsync(id, withPatient: true);
                if (sale is null) return null;
                return new(PharmacyInvoiceDocument.Generate(sale, await settings.GetPharmacyAsync(), theme, reprint),
                    $"bill-{sale.BillNo}.pdf", sale.PatientId)
                    { Number = sale.BillNo, Date = sale.BillDate, Amount = sale.NetAmount, FromPharmacy = true };
            }

            case ClinicDocumentKind.DiagnosticBill:
            {
                var bill = await diagnostics.GetBillAsync(id);
                if (bill is null) return null;
                return new(DiagnosticBillDocument.Generate(bill, await settings.GetClinicAsync(), theme, reprint),
                    $"diagnostic-bill-{bill.BillNo}.pdf", bill.PatientId)
                    { Number = bill.BillNo, Date = bill.BillDate, Amount = bill.FinalAmount };
            }

            case ClinicDocumentKind.ProcedureBill:
            {
                var bill = await procedureBills.GetBillAsync(id);
                if (bill is null) return null;
                return new(ProcedureBillDocument.Generate(bill, await settings.GetClinicAsync(), theme, reprint),
                    $"procedure-bill-{bill.BillNo}.pdf", bill.PatientId)
                    { Number = bill.BillNo, Date = bill.BillDate, Amount = bill.FinalAmount };
            }

            case ClinicDocumentKind.DentalReceipt:
            {
                await using var db = await factory.CreateDbContextAsync();
                var payment = await db.DentalPayments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
                if (payment is null) return null;
                // Re-read: the balance printed on it has to be the balance as stored.
                var dentalCase = await dentist.GetCaseAsync(payment.DentalCaseId);
                if (dentalCase is null) return null;
                return new(DentalReceiptDocument.Generate(payment, dentalCase, await settings.GetClinicAsync(), theme, reprint),
                    $"dental-receipt-{payment.ReceiptNo}.pdf", dentalCase.PatientId)
                    { Number = payment.ReceiptNo, Date = payment.PaidOn, Amount = payment.Amount };
            }

            case ClinicDocumentKind.IpBill:
            {
                var a = await ip.GetAdmissionAsync(id);
                if (a is null) return null;
                // The interim bill while there is no final bill, the final bill once there is.
                var bill = await ip.GetBillAsync(id);
                return new(IpDocuments.Bill(a, bill, a.Payments, await settings.GetClinicAsync(), theme),
                    $"{(bill.IsFinal ? bill.BillNo : "interim-" + a.IpNo)}.pdf", a.PatientId)
                    { Number = bill.IsFinal ? bill.BillNo : "interim " + a.IpNo, Date = bill.UpTo, Amount = bill.Money.Net };
            }

            case ClinicDocumentKind.IpReceipt:
            {
                // By payment alone - what a Collections row carries.
                await using var db = await factory.CreateDbContextAsync();
                var admissionId = await db.IpPayments.AsNoTracking().Where(p => p.Id == id).Select(p => (Guid?)p.AdmissionId).FirstOrDefaultAsync();
                if (admissionId is null) return null;
                return await IpReceiptAsync(admissionId.Value, id);
            }

            default:
                return null;
        }
    }

    public async Task<RenderedDocument?> IpReceiptAsync(Guid admissionId, Guid paymentId)
    {
        var a = await ip.GetAdmissionAsync(admissionId);
        var payment = a?.Payments.FirstOrDefault(p => p.Id == paymentId);
        if (a is null || payment is null) return null;
        return new(IpDocuments.Receipt(a, payment, await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync()),
            $"{payment.ReceiptNo}.pdf", a.PatientId)
            { Number = payment.ReceiptNo, Date = payment.PaidOn, Amount = payment.Amount };
    }
}
