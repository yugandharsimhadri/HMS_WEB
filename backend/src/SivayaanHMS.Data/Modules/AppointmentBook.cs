using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>What other modules ask of the appointment book.</summary>
public static class AppointmentBook
{
    /// <summary>
    /// A corrected name or a new number must reach the patient's appointments too, or the list, the
    /// slip and the WhatsApp reminder keep the old ones. Saved by the caller, with the patient.
    /// </summary>
    public static async Task FollowPatientAsync(AppDbContext db, Patient patient)
    {
        var appointments = await db.Appointments
            .Where(a => a.PatientId == patient.Id && (a.PatientName != patient.Name || a.PatientPhone != patient.Phone))
            .ToListAsync();
        foreach (var a in appointments)
        {
            a.PatientName = patient.Name;
            a.PatientPhone = patient.Phone;
        }
    }

    /// <summary>The patient's appointment still to come with that department on that day, if any.</summary>
    public static Task<Appointment?> ScheduledOnAsync(AppDbContext db, Guid patientId, AppointmentModuleContext module, DateTime day)
    {
        var from = day.Date;
        var to = from.AddDays(1);
        return db.Appointments.AsNoTracking().FirstOrDefaultAsync(a =>
            a.PatientId == patientId && a.ModuleContext == module
            && a.Status == AppointmentStatus.Scheduled && a.ScheduledOn >= from && a.ScheduledOn < to);
    }
}
