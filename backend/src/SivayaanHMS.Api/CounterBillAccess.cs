using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api;

/// <summary>What is settled before any counter bill is saved: whose it is, whether it goes on
/// their IP bill, how it was paid, and the concession allowed on it.</summary>
public sealed record CounterBillStart(Patient Patient, Guid? AdmissionId, string? TransactionNo, ConcessionGrant Concession);

/// <summary>
/// The part every counter bill for a registered patient shares - Diagnostics, the Pathology Lab
/// and procedures. Each module keeps its own bill, lines, number and rules; only this opening,
/// which had been written out three times, is common.
/// </summary>
public static class CounterBillAccess
{
    /// <exception cref="InvalidOperationException">No such patient, or the bill may not go on an IP bill.</exception>
    public static async Task<CounterBillStart> StartCounterBillAsync(
        this ControllerBase controller, AppDbContext db, SettingsService settings, ConcessionBill bill,
        Guid patientId, bool chargeToIp, string? transactionNo, decimal concession, string? concessionReason)
    {
        // The patient's name and number are read, not accepted - they are copied onto the bill
        // and printed on it. The lookup is also the check that the patient is this clinic's.
        var patient = await db.FindPatientAsync(patientId)
            ?? throw new InvalidOperationException("Select a patient first.");

        var admissionId = await IpLink.ResolveAsync(db, settings, patient.Id, chargeToIp);
        return new CounterBillStart(
            patient, admissionId,
            // On the IP bill, nothing was paid here, so there is no payment reference either.
            admissionId is null ? TextRules.NullIfBlank(transactionNo) : null,
            await controller.ConcessionAsync(bill, concession, concessionReason));
    }
}
