using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Messaging;

namespace SivayaanHMS.Tests;

/// <summary>
/// WhatsApp reminders from the Reminders screen. These pin the wording that
/// fills the approved template, that the clinic's WhatsApp switch is obeyed,
/// that each ticked row gets its own answer, and that pressing the button
/// twice does not message a patient twice in a day.
/// </summary>
public sealed class WhatsAppReminderTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Tenant _tenant = new() { Slug = "sunrise", ClinicName = "Sunrise Clinic", IsActive = true, WhatsAppEnabled = true };
    private readonly Clock _clock = new(new DateTime(2026, 11, 29, 9, 0, 0));
    private readonly CapturingSender _sender = new();
    private readonly Guid _withPhone = Guid.NewGuid();
    private readonly Guid _noPhone = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private Guid _apptWithPhone, _apptNoPhone;

    private sealed class Clock(DateTime now) : IClock
    {
        public DateTime Now { get; set; } = now;
    }

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant.Id);
        db.Tenants.Add(_tenant);
        db.Patients.Add(new Patient { Id = _withPhone, PatientNo = "P00001", Name = "Ravi  Kumar", Phone = "98765 43210", Age = 40 });
        db.Patients.Add(new Patient { Id = _noPhone, PatientNo = "P00002", Name = "Sita Devi", Phone = "", Age = 35 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Priya Nair", ConsultationFee = 300m });

        var a1 = new Appointment
        {
            AppointmentNo = "A0001", PatientId = _withPhone, PatientName = "Ravi  Kumar", PatientPhone = "98765 43210",
            DoctorId = _doctor, DoctorName = "Priya Nair", ScheduledOn = new DateTime(2026, 11, 30, 10, 30, 0),
        };
        var a2 = new Appointment
        {
            AppointmentNo = "A0002", PatientId = _noPhone, PatientName = "Sita Devi", PatientPhone = "",
            DoctorId = _doctor, DoctorName = "Priya Nair", ScheduledOn = new DateTime(2026, 11, 30, 11, 0, 0),
        };
        db.Appointments.AddRange(a1, a2);
        await db.SaveChangesAsync();
        _apptWithPhone = a1.Id;
        _apptNoPhone = a2.Id;

        // The clinic's own choice: reminders on WhatsApp (Settings > Features).
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppReminders = true });
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private WhatsAppReminders Service(bool solutionOn = true)
    {
        var factory = _db.CreateFactory(_tenant.Id);
        var settings = new SettingsService(factory);
        return new WhatsAppReminders(
            new AppointmentsService(factory, settings, _clock), settings, factory,
            new FixedTenantContext(_tenant.Id), _sender, _clock,
            Options.Create(new MessagingOptions { WhatsAppEnabled = solutionOn }),
            Options.Create(new SivaComOptions()), Options.Create(new WhatsAppOptions()),
            NullLogger<WhatsAppReminders>.Instance);
    }

    private static ReminderPick Pick(Guid id) => new(ReminderSourceKind.Appointment, id);

    [Fact]
    public void The_template_values_read_as_one_sentence()
    {
        var appointment = new ReminderItem
        {
            SourceKind = ReminderSourceKind.Appointment, PatientName = "Ravi\tKumar", DoctorName = "Priya Nair",
            DueOn = new DateTime(2026, 11, 30, 10, 30, 0),
        };
        var m = WhatsAppReminders.Build(appointment, "Sunrise Clinic");

        Assert.Equal(MessagePurpose.Reminder, m.Purpose);
        Assert.Equal(["Ravi Kumar", "appointment with Dr. Priya Nair at Sunrise Clinic", "Mon, 30 Nov 2026 at 10:30 AM."], m.Parameters);
        Assert.Equal("Hello Ravi Kumar, This is regarding your appointment with Dr. Priya Nair at Sunrise Clinic " +
                     "for Mon, 30 Nov 2026 at 10:30 AM. Thank you, Sivayaan Technologies.", m.Text);

        // A name already carrying the title keeps it as typed; a follow-up has a day, not a time.
        var followUp = new ReminderItem
        {
            SourceKind = ReminderSourceKind.FollowUp, PatientName = "Sita", DoctorName = "Dr Anand Rao", DueOn = new DateTime(2026, 12, 2),
        };
        Assert.Equal(["Sita", "follow-up visit with Dr Anand Rao at Sunrise Clinic", "Wed, 2 Dec 2026."],
            WhatsAppReminders.Build(followUp, "Sunrise Clinic").Parameters);
    }

    [Fact]
    public void Reminder_values_go_to_WhatsApp_with_the_template_names_and_other_messages_without()
    {
        var sender = new WhatsAppCloudMessageSender(new HttpClient(), Options.Create(new WhatsAppOptions()),
            NullLogger<WhatsAppCloudMessageSender>.Instance);

        var reminder = JsonSerializer.Serialize(sender.BodyParameters(new OutboundMessage(MessagePurpose.Reminder, "", ["a", "b", "c"])));
        Assert.Contains("\"parameter_name\":\"name\"", reminder);
        Assert.Contains("\"parameter_name\":\"msg1\"", reminder);
        Assert.Contains("\"parameter_name\":\"msg2\"", reminder);

        var welcome = JsonSerializer.Serialize(sender.BodyParameters(new OutboundMessage(MessagePurpose.Welcome, "", ["a", "b"])));
        Assert.DoesNotContain("parameter_name", welcome);
    }

    [Fact]
    public async Task Ticked_rows_are_sent_at_once_each_with_its_own_answer_and_marked_on_WhatsApp()
    {
        var r = await Service().SendAsync([Pick(_apptWithPhone), Pick(_apptNoPhone), Pick(Guid.NewGuid())], "frontdesk@sunrise");

        Assert.Equal(1, r.Sent);
        Assert.Equal(["sent", "noPhone", "notFound"], r.Results.OrderBy(x => x.Outcome == "sent" ? 0 : x.Outcome == "noPhone" ? 1 : 2).Select(x => x.Outcome));

        var sent = Assert.Single(_sender.Messages);
        Assert.Equal("Ravi Kumar", sent.Parameters[0]);
        Assert.Equal("appointment with Dr. Priya Nair at Sunrise Clinic", sent.Parameters[1]);

        await using var db = _db.CreateContext(_tenant.Id);
        var log = await db.ReminderLogs.SingleAsync();
        Assert.Equal(_apptWithPhone, log.SourceId);
        Assert.Equal(ReminderChannel.Whatsapp, log.Channel);
        Assert.Equal("frontdesk@sunrise", log.ActionedBy);

        var row = (await new AppointmentsService(_db.CreateFactory(_tenant.Id), new SettingsService(_db.CreateFactory(_tenant.Id)), _clock)
            .GetDueRemindersAsync(3)).Single(x => x.SourceId == _apptWithPhone);
        Assert.Equal("WhatsApp sent", row.StatusLabel);
    }

    [Fact]
    public async Task Pressing_the_button_again_the_same_day_does_not_message_the_patient_twice()
    {
        await Service().SendAsync([Pick(_apptWithPhone)], "frontdesk@sunrise");
        var again = await Service().SendAsync([Pick(_apptWithPhone)], "frontdesk@sunrise");

        Assert.Equal("alreadySent", Assert.Single(again.Results).Outcome);
        Assert.Single(_sender.Messages);

        // The next day it is a new reminder.
        _clock.Now = _clock.Now.AddDays(1).Date.AddHours(8);
        Assert.Equal(1, (await Service().SendAsync([Pick(_apptWithPhone)], "frontdesk@sunrise")).Sent);
        await using var db = _db.CreateContext(_tenant.Id);
        Assert.Equal(1, await db.ReminderLogs.CountAsync());
    }

    [Fact]
    public async Task Nothing_is_sent_when_WhatsApp_is_off_for_the_clinic_or_the_solution()
    {
        await using (var db = _db.CreateContext(_tenant.Id))
        {
            await db.Tenants.Where(t => t.Id == _tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.WhatsAppEnabled, false));
        }

        var status = await Service().StatusAsync();
        Assert.False(status.Available);
        Assert.Contains("not enabled for this clinic", status.Reason);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendAsync([Pick(_apptWithPhone)], "x"));

        await using (var db = _db.CreateContext(_tenant.Id))
        {
            await db.Tenants.Where(t => t.Id == _tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.WhatsAppEnabled, true));
        }
        Assert.True((await Service().StatusAsync()).Available);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(solutionOn: false).SendAsync([Pick(_apptWithPhone)], "x"));

        // On for the clinic, but the clinic has not chosen reminders on WhatsApp.
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppReminders = false });
        var off = await Service().StatusAsync();
        Assert.False(off.Available);
        Assert.Contains("Settings > Features", off.Reason);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendAsync([Pick(_apptWithPhone)], "x"));

        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public async Task A_vaccine_due_is_on_the_list_and_its_reminder_names_the_vaccine()
    {
        var child = Guid.NewGuid();
        var vaccine = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant.Id))
        {
            // Due tomorrow: six weeks old then.
            db.Patients.Add(new Patient
            {
                Id = child, PatientNo = "P00003", Name = "Baby Aarav", Phone = "98765 40002",
                DateOfBirth = _clock.Now.Date.AddDays(1 - 42), Age = 0,
            });
            db.VaccineMasters.Add(new VaccineMaster { Id = vaccine, Name = "Pentavalent", DoseNumber = 1, RecommendedAgeDays = 42, Active = true });
            await db.SaveChangesAsync();
        }
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppReminders = true, PediatricsEnabled = true });

        var appointments = new AppointmentsService(_db.CreateFactory(_tenant.Id), new SettingsService(_db.CreateFactory(_tenant.Id)), _clock);
        var row = (await appointments.GetDueRemindersAsync(3)).Single(r => r.SourceKind == ReminderSourceKind.VaccineDue);
        Assert.Equal(AppointmentsService.VaccineDueId(child, vaccine), row.SourceId);
        Assert.Equal("Pentavalent vaccine due", row.Description);

        Assert.Equal(["Baby Aarav", "Pentavalent vaccination at Sunrise Clinic", "Mon, 30 Nov 2026."],
            WhatsAppReminders.Build(row, "Sunrise Clinic").Parameters);

        var r = await Service().SendAsync([new ReminderPick(ReminderSourceKind.VaccineDue, row.SourceId)], "nurse@sunrise");
        Assert.Equal(1, r.Sent);
        Assert.Equal("WhatsApp sent", (await appointments.GetDueRemindersAsync(3)).Single(x => x.SourceId == row.SourceId).StatusLabel);
    }
}

/// <summary>The SivaCom side of a reminder batch: one request, an answer per item.</summary>
public sealed class SivaComReminderBatchTests
{
    private readonly StubHandler _http = new();

    private SivaComMessageSender Sender() => new(
        new SivaComClient(new HttpClient(_http), Options.Create(new SivaComOptions
        {
            BaseUrl = "https://comm.test", ClientId = "hms-web", KeyId = "k1", Secret = "test-signing-secret", TimeoutSeconds = 5,
        }), NullLogger<SivaComClient>.Instance),
        NullLogger<SivaComMessageSender>.Instance);

    private static BatchMessage Reminder(string reference) =>
        new(reference, "9876543210", new OutboundMessage(MessagePurpose.Reminder, "", ["Ravi", "appointment", "Mon"]));

    [Fact]
    public async Task A_batch_is_one_request_and_each_item_gets_its_own_answer()
    {
        _http.Script.Enqueue(_ => StubHandler.Json(202, new
        {
            success = true, status = "QUEUED",
            results = new object[]
            {
                new { clientReference = "reminder-a", success = true, status = "QUEUED" },
                new { clientReference = "reminder-b", success = false, status = "INVALID_REQUEST", message = "phone is not a number with a usable country code." },
            },
        }));

        var r = await Sender().SendBatchAsync([Reminder("reminder-a"), Reminder("reminder-b")]);

        var (request, body) = Assert.Single(_http.Seen);
        Assert.EndsWith("/api/v1/messages/reminders", request.RequestUri!.AbsolutePath);
        Assert.Equal(2, JsonDocument.Parse(body).RootElement.GetProperty("items").GetArrayLength());
        Assert.True(r[0].Sent);
        Assert.False(r[1].Sent);
        Assert.Contains("country code", r[1].Error);
    }

    [Fact]
    public async Task A_refused_batch_fails_every_item_with_the_reason()
    {
        _http.Script.Enqueue(_ => StubHandler.Json(400, new
        {
            success = false, status = "INVALID_REQUEST", message = "No reminder template is configured for this application.",
        }));

        var r = await Sender().SendBatchAsync([Reminder("reminder-a"), Reminder("reminder-b")]);

        Assert.All(r, x => Assert.False(x.Sent));
        Assert.All(r, x => Assert.Contains("No reminder template", x.Error));
    }
}
