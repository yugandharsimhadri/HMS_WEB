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
[Trait("Category", TestCategory.Integration)]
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
        var m = WhatsAppReminders.Build(appointment, new ClinicContact("Sunrise Clinic", "0866 2412345"), new DateTime(2026, 11, 29));

        // hms_appointment_reminder: patient_name, hospital_name, doctor_name, appointment_date, appointment_time, phone_number.
        Assert.Equal(MessagePurpose.AppointmentReminder, m.Purpose);
        Assert.Equal(["Ravi Kumar", "Sunrise Clinic", "Dr. Priya Nair", "Mon, 30 Nov 2026", "10:30 AM", "0866 2412345"], m.Parameters);
        Assert.Equal("Hello Ravi Kumar, this is a reminder of your appointment at Sunrise Clinic with Dr. Priya Nair on " +
                     "Mon, 30 Nov 2026 at 10:30 AM. Please arrive 30 minutes early. To reschedule, call 0866 2412345 during working hours.", m.Text);

        // A name already carrying the title keeps it as typed.
        var followUp = new ReminderItem
        {
            SourceKind = ReminderSourceKind.FollowUp, PatientName = "Sita", DoctorName = "Dr Anand Rao", DueOn = new DateTime(2026, 12, 2),
        };
        // hms_followup_reminder: patient_name, hospital_name, followup_date, phone_number.
        var f = WhatsAppReminders.Build(followUp, new ClinicContact("Sunrise Clinic", "0866 2412345"), new DateTime(2026, 11, 29));
        Assert.Equal(MessagePurpose.Reminder, f.Purpose);
        Assert.Equal(["Sita", "Sunrise Clinic", "Wed, 2 Dec 2026", "0866 2412345"], f.Parameters);
        Assert.Equal("Hello Sita, your follow-up visit at Sunrise Clinic is due on Wed, 2 Dec 2026. Please call 0866 2412345 to book an appointment. Thank you.", f.Text);

        // Overdue: due today, not on a day already gone. No phone in Settings: still a sentence.
        Assert.Equal(["Sita", "Sunrise Clinic", "Sat, 5 Dec 2026", "our clinic number"],
            WhatsAppReminders.Build(followUp, new ClinicContact("Sunrise Clinic", ""), new DateTime(2026, 12, 5)).Parameters);
    }

    [Fact]
    public void Reminder_values_go_to_WhatsApp_with_the_template_names_and_other_messages_without()
    {
        var sender = new WhatsAppCloudMessageSender(new HttpClient(), Options.Create(new WhatsAppOptions()),
            NullLogger<WhatsAppCloudMessageSender>.Instance);

        var reminder = JsonSerializer.Serialize(sender.BodyParameters(new OutboundMessage(MessagePurpose.Reminder, "", ["a", "b", "c", "d"])));
        Assert.Contains("\"parameter_name\":\"patient_name\"", reminder);
        Assert.Contains("\"parameter_name\":\"followup_date\"", reminder);
        Assert.Contains("\"parameter_name\":\"phone_number\"", reminder);

        var appointment = JsonSerializer.Serialize(sender.BodyParameters(new OutboundMessage(MessagePurpose.AppointmentReminder, "", ["a", "b", "c", "d", "e", "f"])));
        Assert.Contains("\"parameter_name\":\"appointment_time\"", appointment);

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
        Assert.Equal(MessagePurpose.AppointmentReminder, sent.Purpose);
        Assert.Equal(["Ravi Kumar", "Sunrise Clinic", "Dr. Priya Nair", "Mon, 30 Nov 2026", "10:30 AM", "our clinic number"], sent.Parameters);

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
    public async Task A_vaccine_due_is_on_the_list_and_goes_on_the_follow_up_template()
    {
        var child = Guid.NewGuid();
        var vaccine = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant.Id))
        {
            // Due tomorrow: six weeks old then.
            var baby = new Patient
            {
                Id = child, PatientNo = "P00003", Name = "Baby Aarav", Phone = "98765 40002",
                DateOfBirth = _clock.Now.Date.AddDays(1 - 42), Age = 0,
            };
            db.Patients.Add(baby);
            db.VaccineMasters.Add(new VaccineMaster { Id = vaccine, Name = "Pentavalent", DoseNumber = 1, RecommendedAgeDays = 42, Active = true });
            await db.SaveChangesAsync();

            // Registered at birth. Reminders only cover doses falling due on
            // or after the day the patient joined, so when they joined is now
            // part of the setup - and CreatedAt is stamped by the context's
            // own clock on insert, which here is the real one rather than
            // this test's fixed date, so it is backdated explicitly.
            baby.CreatedAt = baby.DateOfBirth!.Value;
            await db.SaveChangesAsync();
        }
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppReminders = true, PediatricsEnabled = true });

        var appointments = new AppointmentsService(_db.CreateFactory(_tenant.Id), new SettingsService(_db.CreateFactory(_tenant.Id)), _clock);
        var row = (await appointments.GetDueRemindersAsync(3)).Single(r => r.SourceKind == ReminderSourceKind.VaccineDue);
        Assert.Equal(AppointmentsService.VaccineDueId(child, vaccine), row.SourceId);
        Assert.Equal("Pentavalent vaccine due", row.Description);

        Assert.Equal(["Baby Aarav", "Sunrise Clinic", "Mon, 30 Nov 2026", "0866 2412345"],
            WhatsAppReminders.Build(row, new ClinicContact("Sunrise Clinic", "0866 2412345"), _clock.Now.Date).Parameters);

        var r = await Service().SendAsync([new ReminderPick(ReminderSourceKind.VaccineDue, row.SourceId)], "nurse@sunrise");
        Assert.Equal(1, r.Sent);
        Assert.Equal("WhatsApp sent", (await appointments.GetDueRemindersAsync(3)).Single(x => x.SourceId == row.SourceId).StatusLabel);
    }

    /// <summary>Seeds a six-week-old due three vaccines (two tomorrow, one the day
    /// after) and a follow-up with the doctor tomorrow.</summary>
    private async Task<Guid> ChildDueSeveralThingsAsync()
    {
        var child = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant.Id))
        {
            var baby = new Patient
            {
                Id = child, PatientNo = "P00004", Name = "Baby Diya", Phone = "98765 40004",
                DateOfBirth = _clock.Now.Date.AddDays(1 - 42), Age = 0,
            };
            db.Patients.Add(baby);
            db.VaccineMasters.AddRange(
                new VaccineMaster { Name = "Pentavalent", DoseNumber = 1, RecommendedAgeDays = 42, Active = true, SequenceOrder = 1 },
                new VaccineMaster { Name = "OPV", DoseNumber = 1, RecommendedAgeDays = 42, Active = true, SequenceOrder = 2 },
                new VaccineMaster { Name = "Rotavirus", DoseNumber = 1, RecommendedAgeDays = 43, Active = true, SequenceOrder = 3 });
            db.Visits.Add(new Visit
            {
                VisitNo = "V00001", PatientId = child, DoctorId = _doctor, ScheduledOn = _clock.Now.AddDays(-7),
                Status = VisitStatus.Completed, FollowUpOn = _clock.Now.Date.AddDays(1),
            });
            await db.SaveChangesAsync();

            // Registered at birth - see the note on Baby Aarav above.
            baby.CreatedAt = baby.DateOfBirth!.Value;
            await db.SaveChangesAsync();
        }
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppReminders = true, PediatricsEnabled = true });
        return child;
    }

    private AppointmentsService Appointments() =>
        new(_db.CreateFactory(_tenant.Id), new SettingsService(_db.CreateFactory(_tenant.Id)), _clock);

    [Fact]
    public async Task A_patient_due_several_things_is_one_row_naming_them_all()
    {
        var child = await ChildDueSeveralThingsAsync();

        var row = Assert.Single(await Appointments().GetDueRemindersAsync(3), r => r.PatientId == child);
        Assert.Equal(4, row.Parts.Count);
        Assert.Equal(_clock.Now.Date.AddDays(1), row.DueOn);
        Assert.Equal("Follow-up with Priya Nair · Vaccines due: OPV, Pentavalent · Rotavirus vaccine due 1 Dec", row.Description);
        Assert.Equal("98765 40004", row.PatientPhone);
        Assert.Equal("5 weeks", row.PatientAge);
        Assert.False(row.IsReminded);

        // One message for the patient, naming everything.
        var r = await Service().SendAsync([new ReminderPick(row.SourceKind, row.SourceId)], "nurse@sunrise", leadDays: 3);
        Assert.Equal(1, r.Sent);
        var sent = Assert.Single(_sender.Messages);
        Assert.Equal(MessagePurpose.Reminder, sent.Purpose);
        Assert.Equal(["Baby Diya", "Sunrise Clinic", "Mon, 30 Nov 2026", "our clinic number"], sent.Parameters);

        // Every reminder in the row is marked sent, so the row reads sent.
        await using (var db = _db.CreateContext(_tenant.Id))
            Assert.Equal(4, await db.ReminderLogs.CountAsync(l => l.PatientId == child && l.Channel == ReminderChannel.Whatsapp));
        Assert.Equal("WhatsApp sent", (await Appointments().GetDueRemindersAsync(3)).Single(x => x.PatientId == child).StatusLabel);
    }

    /// <summary>A patient seen on <paramref name="seenOn"/> (completed), with a
    /// follow-up date when given.</summary>
    private async Task<Guid> PatientSeenAsync(string name, DateTime seenOn, DateTime? followUpOn = null)
    {
        var id = Guid.NewGuid();
        await using var db = _db.CreateContext(_tenant.Id);
        db.Patients.Add(new Patient { Id = id, PatientNo = "P" + Random.Shared.Next(10000, 99999), Name = name, Phone = "98765 41111", Age = 30 });
        db.Visits.Add(new Visit
        {
            VisitNo = "V" + Random.Shared.Next(10000, 99999), PatientId = id, DoctorId = _doctor, ScheduledOn = seenOn,
            Status = VisitStatus.Completed, FollowUpOn = followUpOn,
        });
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task Only_the_doctors_follow_up_date_makes_a_follow_up_reminder()
    {
        // Seen three months ago less a day, no follow-up date: nothing on the list.
        var noDate = await PatientSeenAsync("Anil Rao", new DateTime(2026, 8, 30, 10, 0, 0));
        // The doctor set a follow-up date for tomorrow: on the list, with the last visit.
        var seen = new DateTime(2026, 11, 20, 10, 0, 0);
        var withDate = await PatientSeenAsync("Kiran Das", seen, followUpOn: new DateTime(2026, 11, 30));

        var rows = await Appointments().GetDueRemindersAsync(3);
        Assert.DoesNotContain(rows, r => r.PatientId == noDate);
        var row = Assert.Single(rows, r => r.PatientId == withDate);
        Assert.Equal(ReminderSourceKind.FollowUp, row.SourceKind);
        Assert.Equal(new DateTime(2026, 11, 30), row.DueOn);
        Assert.Equal(seen, row.LastVisitOn);
        Assert.Equal("30Y", row.PatientAge);
    }

    [Fact]
    public void A_childs_age_is_said_the_way_the_vaccination_schedule_counts_it()
    {
        var today = new DateTime(2026, 12, 6);
        Assert.Equal("5 days", AppointmentsService.AgeToday(today.AddDays(-5), 0, 0, today));
        Assert.Equal("6 weeks", AppointmentsService.AgeToday(today.AddDays(-42), 0, 0, today));
        Assert.Equal("4M", AppointmentsService.AgeToday(new DateTime(2026, 8, 1), 0, 0, today));
        Assert.Equal("1Y 6M", AppointmentsService.AgeToday(new DateTime(2025, 6, 6), 0, 0, today));
        Assert.Equal("32Y", AppointmentsService.AgeToday(null, 32, 0, today));
    }

    [Fact]
    public async Task A_follow_up_leaves_the_list_once_the_patient_has_come_back()
    {
        var seen = _clock.Now.AddDays(-10);
        var patient = await PatientSeenAsync("Ravi Teja", seen, followUpOn: _clock.Now.Date.AddDays(1));
        var row = Assert.Single(await Appointments().GetDueRemindersAsync(3), r => r.PatientId == patient);
        Assert.Equal("Follow-up with Priya Nair", row.Description);
        Assert.Equal(seen, row.LastVisitOn);

        await using (var db = _db.CreateContext(_tenant.Id))
        {
            db.Visits.Add(new Visit { VisitNo = "V99002", PatientId = patient, DoctorId = _doctor, ScheduledOn = _clock.Now.AddHours(-1), Status = VisitStatus.Completed });
            await db.SaveChangesAsync();
        }
        Assert.DoesNotContain(await Appointments().GetDueRemindersAsync(3), r => r.PatientId == patient);
    }

    [Fact]
    public async Task The_filter_shows_follow_ups_or_vaccinations_or_appointments()
    {
        var child = await ChildDueSeveralThingsAsync();
        var appointments = Appointments();

        var followUps = await appointments.GetDueRemindersAsync(3, ReminderFilter.FollowUp);
        var childFollowUp = Assert.Single(followUps, r => r.PatientId == child);
        Assert.Equal(ReminderSourceKind.FollowUp, childFollowUp.SourceKind);
        Assert.Empty(childFollowUp.Parts);
        Assert.DoesNotContain(followUps, r => r.SourceKind == ReminderSourceKind.Appointment);

        var vaccines = Assert.Single(await appointments.GetDueRemindersAsync(3, ReminderFilter.Vaccination), r => r.PatientId == child);
        Assert.Equal(3, vaccines.Parts.Count);
        Assert.All(vaccines.Parts, p => Assert.Equal(ReminderSourceKind.VaccineDue, p.SourceKind));

        var booked = await appointments.GetDueRemindersAsync(3, ReminderFilter.Appointment);
        Assert.All(booked, r => Assert.Equal(ReminderSourceKind.Appointment, r.SourceKind));
        Assert.Contains(booked, r => r.SourceId == _apptWithPhone);

        // Marking under a filter marks only what that filter showed.
        await appointments.SetReminderRowAsync(vaccines.SourceKind, vaccines.SourceId, child, vaccines.DueOn, reminded: true, leadDays: 3, null, ReminderFilter.Vaccination);
        var all = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == child);
        Assert.False(all.IsReminded);
        Assert.False(Assert.Single(all.Parts, p => p.SourceKind == ReminderSourceKind.FollowUp).IsReminded);
    }

    [Fact]
    public async Task The_summary_counts_patients_reminded_today_and_this_week_and_names_the_last_one()
    {
        var child = await ChildDueSeveralThingsAsync();
        var appointments = Appointments();

        // Yesterday (Saturday): Ravi on WhatsApp.
        _clock.Now = new DateTime(2026, 11, 28, 18, 0, 0);
        Assert.Equal(1, (await Service().SendAsync([Pick(_apptWithPhone)], "frontdesk@sunrise")).Sent);

        // Today (Sunday): the child's combined row marked by hand - four reminders, one patient.
        _clock.Now = new DateTime(2026, 11, 29, 9, 30, 0);
        var row = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == child);
        await appointments.SetReminderRowAsync(row.SourceKind, row.SourceId, child, row.DueOn, reminded: true, leadDays: 3, "nurse@sunrise");

        var s = await appointments.GetReminderSummaryAsync();
        Assert.Equal(1, s.Today);
        Assert.Equal(0, s.TodayWhatsApp);
        Assert.Equal(new DateTime(2026, 11, 23), s.WeekStartsOn);
        Assert.Equal(2, s.ThisWeek);
        Assert.Equal(1, s.ThisWeekWhatsApp);
        Assert.Equal(7, s.LastSevenDays.Count);
        Assert.Equal([1, 1], s.LastSevenDays.TakeLast(2).Select(d => d.Count));
        Assert.Equal("Baby Diya", s.LastSent!.PatientName);
        Assert.Equal(ReminderChannel.OnScreen, s.LastSent.Channel);
        Assert.Equal("nurse@sunrise", s.LastSent.By);

        // Each row carries when its patient was last reminded, and how.
        var ravi = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == _withPhone);
        Assert.Equal(new DateTime(2026, 11, 28, 18, 0, 0), ravi.LastRemindedOn);
        Assert.Equal(ReminderChannel.Whatsapp, ravi.LastRemindedVia);
    }

    [Fact]
    public void A_combined_message_names_the_appointment_day_not_an_overdue_dose()
    {
        var today = new DateTime(2026, 12, 5);
        ReminderItem Vaccine(string name, DateTime due) => new()
        {
            SourceKind = ReminderSourceKind.VaccineDue, SourceId = Guid.NewGuid(), PatientName = "Baby Diya",
            VaccineName = name, Description = $"{name} vaccine due", DueOn = due,
        };
        var appointment = new ReminderItem
        {
            SourceKind = ReminderSourceKind.Appointment, SourceId = Guid.NewGuid(), PatientName = "Baby Diya",
            DoctorName = "A. Kumar", DueOn = new DateTime(2026, 12, 6, 10, 0, 0),
        };
        var row = Assert.Single(AppointmentsService.CombinePerPatient(
            [Vaccine("BCG", new DateTime(2026, 10, 25)), Vaccine("Hib", new DateTime(2026, 12, 6)), appointment]));

        var m = WhatsAppReminders.Build(row, new ClinicContact("Sunrise Clinic", "0866 2412345"), today);
        Assert.Equal(MessagePurpose.AppointmentReminder, m.Purpose);
        Assert.Equal(["Baby Diya", "Sunrise Clinic", "Dr. A. Kumar", "Sun, 6 Dec 2026", "10:00 AM", "0866 2412345"], m.Parameters);

        // Vaccines only: the first one still ahead, not the overdue one.
        var vaccines = Assert.Single(AppointmentsService.CombinePerPatient(
            [Vaccine("BCG", new DateTime(2026, 10, 25)), Vaccine("Hib", new DateTime(2026, 12, 6))]));
        Assert.Equal("Sun, 6 Dec 2026", WhatsAppReminders.Build(vaccines, new ClinicContact("Sunrise Clinic", "0866 2412345"), today).Parameters[2]);
    }

    [Fact]
    public async Task Marking_a_combined_row_marks_every_reminder_in_it_and_unmarking_clears_them_all()
    {
        var child = await ChildDueSeveralThingsAsync();
        var appointments = Appointments();
        var row = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == child);

        await appointments.SetReminderRowAsync(row.SourceKind, row.SourceId, child, row.DueOn, reminded: true, leadDays: 3, "desk@sunrise");
        var marked = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == child);
        Assert.True(marked.IsReminded);
        Assert.All(marked.Parts, p => Assert.True(p.IsReminded));

        // A narrower window shows only tomorrow's reminders; marking it leaves the day after's alone.
        await appointments.SetReminderRowAsync(marked.SourceKind, marked.SourceId, child, marked.DueOn, reminded: false, leadDays: 3, null);
        var narrow = (await appointments.GetDueRemindersAsync(1)).Single(r => r.PatientId == child);
        Assert.Equal(3, narrow.Parts.Count);
        await appointments.SetReminderRowAsync(narrow.SourceKind, narrow.SourceId, child, narrow.DueOn, reminded: true, leadDays: 1, null);

        var wide = (await appointments.GetDueRemindersAsync(3)).Single(r => r.PatientId == child);
        Assert.False(wide.IsReminded);
        Assert.Equal("Rotavirus vaccine due", Assert.Single(wide.Parts, p => !p.IsReminded).Description);
        Assert.Equal(_clock.Now.Date.AddDays(2), wide.DueOn);
    }
}

/// <summary>The SivaCom side of a reminder batch: one request, an answer per item.</summary>
[Trait("Category", TestCategory.Integration)]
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

    [Fact]
    public async Task Follow_up_and_appointment_reminders_go_as_separate_batches_naming_their_purpose()
    {
        _http.Script.Enqueue(_ => StubHandler.Json(202, new { success = true, status = "QUEUED", results = new[] { new { clientReference = "reminder-a", success = true, status = "QUEUED" } } }));
        _http.Script.Enqueue(_ => StubHandler.Json(202, new { success = true, status = "QUEUED", results = new[] { new { clientReference = "reminder-b", success = true, status = "QUEUED" } } }));
        var appointment = new BatchMessage("reminder-b", "9876543210",
            new OutboundMessage(MessagePurpose.AppointmentReminder, "", ["Ravi", "Sunrise Clinic", "Dr. Priya Nair", "Mon, 30 Nov 2026", "10:30 AM", "0866 2412345"]));

        var r = await Sender().SendBatchAsync([Reminder("reminder-a"), appointment]);

        Assert.All(r, x => Assert.True(x.Sent));
        Assert.Equal(2, _http.Seen.Count);
        Assert.Equal(["Reminder", "AppointmentReminder"],
            _http.Seen.Select(s => JsonDocument.Parse(s.Body).RootElement.GetProperty("purpose").GetString()));
    }
}
