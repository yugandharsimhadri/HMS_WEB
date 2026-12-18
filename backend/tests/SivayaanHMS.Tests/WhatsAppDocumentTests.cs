using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Messaging;

namespace SivayaanHMS.Tests;

/// <summary>
/// Bills and prescriptions on WhatsApp, and the appointment welcome. These pin the
/// two switches (platform support's per-clinic WhatsApp, and the clinic's own
/// choice per kind), that the PDF sent is the one the print button builds, and
/// that it goes to the number on the patient's record.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class WhatsAppDocumentTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Tenant _tenant = new() { Slug = "sunrise", ClinicName = "Sunrise Clinic", IsActive = true, WhatsAppEnabled = true };
    private readonly CapturingSender _sender = new();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _noPhone = Guid.NewGuid();
    private readonly Guid _bill = Guid.NewGuid();
    private readonly Guid _billNoPhone = Guid.NewGuid();
    private readonly Guid _appointment = Guid.NewGuid();
    private readonly Guid _cancelled = Guid.NewGuid();

    private sealed class Clock : IClock
    {
        public DateTime Now { get; } = new(2026, 12, 1, 10, 0, 0);
    }

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant.Id);
        db.Tenants.Add(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "98765 43210", Age = 40 });
        db.Patients.Add(new Patient { Id = _noPhone, PatientNo = "P00002", Name = "Sita Devi", Phone = "", Age = 35 });
        db.DiagnosticBills.Add(new DiagnosticBill { Id = _bill, BillNo = "DB0001", PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", TotalAmount = 1500, FinalAmount = 1250, BillDate = new DateTime(2026, 12, 1, 9, 15, 0) });
        db.DiagnosticBills.Add(new DiagnosticBill { Id = _billNoPhone, BillNo = "DB0002", PatientId = _noPhone, PatientName = "Sita Devi", PatientNo = "P00002", TotalAmount = 300, FinalAmount = 300 });
        var doctor = new Doctor { Name = "Priya Nair", ConsultationFee = 300m };
        db.Doctors.Add(doctor);
        // Booked as "Ravi K" with an old number; the patient has been edited since.
        db.Appointments.Add(new Appointment
        {
            Id = _appointment, AppointmentNo = "AP0001", PatientId = _patient, PatientName = "Ravi K", PatientPhone = "90000 00000",
            DoctorId = doctor.Id, DoctorName = "Priya Nair", ScheduledOn = new DateTime(2026, 12, 2, 10, 30, 0),
        });
        db.Appointments.Add(new Appointment
        {
            Id = _cancelled, AppointmentNo = "AP0002", PatientId = _patient, PatientName = "Ravi Kumar", PatientPhone = "98765 43210",
            DoctorId = doctor.Id, DoctorName = "Priya Nair", ScheduledOn = new DateTime(2026, 12, 3, 9, 0, 0), Status = AppointmentStatus.Cancelled,
        });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task Opt(bool bills, bool prescriptions = false) =>
        new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppBills = bills, WhatsAppPrescriptions = prescriptions });

    private WhatsAppMessages Service()
    {
        var factory = _db.CreateFactory(_tenant.Id);
        var settings = new SettingsService(factory);
        var clock = new Clock();
        var documents = new ClinicDocuments(
            new OpdService(factory, clock, NullLogger<OpdService>.Instance),
            new PharmacyService(factory, clock, NullLogger<PharmacyService>.Instance), settings,
            new DiagnosticsService(factory), new ProcedureBillsService(factory),
            new DentistService(factory, clock), new InpatientService(factory, settings, clock), factory);
        return new WhatsAppMessages(documents, settings, factory, new FixedTenantContext(_tenant.Id), _sender, clock,
            Options.Create(new MessagingOptions()), Options.Create(new SivaComOptions()), Options.Create(new WhatsAppOptions()),
            NullLogger<WhatsAppMessages>.Instance);
    }

    [Fact]
    public async Task A_bill_goes_as_the_printed_pdf_to_the_patient_once_the_clinic_has_chosen_bills()
    {
        await Opt(bills: true);
        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveClinicAsync(new ClinicProfile { Name = "Sunrise Clinic", Phone = "0866 2412345" });
        var status = await Service().StatusAsync();
        Assert.True(status.Bills);
        Assert.False(status.Prescriptions);

        var r = await Service().SendDocumentAsync(ClinicDocumentKind.DiagnosticBill, _bill, "desk@sunrise");

        Assert.True(r!.Sent);
        Assert.Contains("Ravi Kumar", r.Message);
        var sent = Assert.Single(_sender.Messages);
        Assert.Equal(MessagePurpose.Bill, sent.Purpose);
        // hms_bill_generated: patient_name, bill_number, bill_date, hospital_name, amount, phone_number.
        Assert.Equal(["Ravi Kumar", "DB0001", "1 Dec 2026", "Sunrise Clinic", "1,250.00", "0866 2412345"], sent.Parameters);
        Assert.StartsWith("Hello Ravi Kumar, bill DB0001 dated 1 Dec 2026 has been generated at Sunrise Clinic. The amount is Rs. 1,250.00.", sent.Text);
        Assert.Equal("diagnostic-bill-DB0001.pdf", sent.Document!.FileName);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(sent.Document.Content, 0, 4));
    }

    [Fact]
    public void A_prescription_names_the_visit_and_the_doctor_and_blank_settings_still_read()
    {
        var doc = new RenderedDocument([], "prescription-V00012.pdf", Guid.NewGuid())
            { Number = "V00012", Date = new DateTime(2026, 12, 6, 11, 0, 0), DoctorName = "A. Kumar" };

        var m = WhatsAppMessages.Prescription("Baby  Diya", new ClinicContact("Twinkle Children Hospital", "83410 00069"), doc);
        Assert.Equal(MessagePurpose.Prescription, m.Purpose);
        // hms_prescription_ready: patient_name, hospital_name, visit_date, doctor_name, phone_number.
        Assert.Equal(["Baby Diya", "Twinkle Children Hospital", "6 Dec 2026", "Dr. A. Kumar", "83410 00069"], m.Parameters);

        // No phone in Settings: still a sentence, never a blank value WhatsApp would refuse.
        var bare = WhatsAppMessages.Prescription("Baby Diya", new ClinicContact("", ""), doc with { DoctorName = null });
        Assert.Equal(["Baby Diya", "our clinic", "6 Dec 2026", "the doctor", "our clinic number"], bare.Parameters);
        Assert.All(bare.Parameters, p => Assert.False(string.IsNullOrWhiteSpace(p)));
    }

    [Fact]
    public async Task Nothing_goes_unless_both_the_platform_and_the_clinic_said_yes()
    {
        // The clinic has not chosen bills on WhatsApp.
        await Opt(bills: false, prescriptions: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendDocumentAsync(ClinicDocumentKind.DiagnosticBill, _bill, "x"));
        Assert.Contains("Bills on WhatsApp are switched off", ex.Message);

        // The clinic has, but platform support has WhatsApp off for it.
        await Opt(bills: true);
        await using (var db = _db.CreateContext(_tenant.Id))
            await db.Tenants.Where(t => t.Id == _tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.WhatsAppEnabled, false));
        var status = await Service().StatusAsync();
        Assert.False(status.Available);
        Assert.False(status.Bills);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendDocumentAsync(ClinicDocumentKind.DiagnosticBill, _bill, "x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendWelcomeAsync(_appointment, "x"));

        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public async Task No_phone_on_file_or_no_such_bill_is_said_plainly()
    {
        await Opt(bills: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendDocumentAsync(ClinicDocumentKind.DiagnosticBill, _billNoPhone, "x"));
        Assert.Equal("Sita Devi has no phone number on file.", ex.Message);
        Assert.Null(await Service().SendDocumentAsync(ClinicDocumentKind.DiagnosticBill, Guid.NewGuid(), "x"));
        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public async Task The_welcome_fills_the_common_template_with_the_booking_and_the_patient_as_on_file()
    {
        var r = await Service().SendWelcomeAsync(_appointment, "desk@sunrise");

        Assert.True(r!.Sent);
        var sent = Assert.Single(_sender.Messages);
        Assert.Equal(MessagePurpose.Common, sent.Purpose);
        // The name on the patient's record now, not the one it was booked under.
        Assert.Equal(["Ravi Kumar", "Welcome to Sunrise Clinic. Your appointment with Dr. Priya Nair is booked for Wed, 2 Dec 2026 at 10:30 AM."],
            sent.Parameters);
        Assert.Null(sent.Document);

        await using var db = _db.CreateContext(_tenant.Id);
        Assert.Equal(new Clock().Now, (await db.Appointments.SingleAsync(a => a.Id == _appointment)).WelcomeSentAt);
    }

    [Fact]
    public async Task The_welcome_goes_by_itself_only_when_the_clinic_chose_it()
    {
        Assert.False((await Service().StatusAsync()).Welcome);
        Assert.Null(await Service().SendWelcomeOnBookingAsync(_appointment, "x"));
        Assert.Empty(_sender.Messages);

        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppWelcome = true });
        Assert.True((await Service().StatusAsync()).Welcome);
        Assert.True((await Service().SendWelcomeOnBookingAsync(_appointment, "x"))!.Sent);
        Assert.Single(_sender.Messages);
    }

    [Fact]
    public async Task No_welcome_for_a_cancelled_appointment_and_no_exception_from_the_automatic_one()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().SendWelcomeAsync(_cancelled, "x"));

        await new SettingsService(_db.CreateFactory(_tenant.Id)).SaveGeneralAsync(new GeneralSettings { WhatsAppWelcome = true });
        var r = await Service().SendWelcomeOnBookingAsync(_cancelled, "x");
        Assert.False(r!.Sent);
        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public void The_welcome_stays_inside_one_template_value()
    {
        var m = WhatsAppMessages.Welcome("Ravi", new string('C', 300), "Dr Priya", new DateTime(2026, 12, 2, 10, 30, 0));
        Assert.True(m.Parameters[1].Length <= WhatsAppMessages.MaxMessageLength);
        Assert.Equal("Ravi", m.Parameters[0]);
    }

    [Fact]
    public void Bill_and_prescription_go_to_WhatsApp_with_the_pdf_as_the_header_by_media_id()
    {
        var http = new StubHandler();
        http.Script.Enqueue(_ => StubHandler.Json(200, new { id = "media-1" }));
        http.Script.Enqueue(_ => StubHandler.Json(200, new { messages = new[] { new { id = "wamid.1" } } }));
        var sender = new WhatsAppCloudMessageSender(new HttpClient(http),
            Options.Create(new WhatsAppOptions { AccessToken = "t", PhoneNumberId = "123", DefaultCountryCode = "91" }),
            NullLogger<WhatsAppCloudMessageSender>.Instance);

        var message = new OutboundMessage(MessagePurpose.Bill, "", ["Ravi", "INV00001", "1 Dec 2026", "Sunrise Clinic", "120.00", "0866 2412345"])
            { Document = new MessageDocument("bill-1.pdf", "%PDF-1.7"u8.ToArray()) };
        Assert.True(sender.SendAsync("98765 43210", message).GetAwaiter().GetResult());

        Assert.EndsWith("/123/media", http.Seen[0].Request.RequestUri!.AbsolutePath);
        var template = JsonDocument.Parse(http.Seen[1].Body).RootElement.GetProperty("template");
        Assert.Equal("hms_bill_generated", template.GetProperty("name").GetString());
        var components = template.GetProperty("components");
        var document = components[0].GetProperty("parameters")[0].GetProperty("document");
        Assert.Equal("media-1", document.GetProperty("id").GetString());
        Assert.Equal("bill-1.pdf", document.GetProperty("filename").GetString());
        Assert.Equal(["patient_name", "bill_number", "bill_date", "hospital_name", "amount", "phone_number"],
            components[1].GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("parameter_name").GetString()));
    }

    [Fact]
    public async Task Through_SivaCom_a_bill_posts_its_pdf_to_documents_and_a_message_to_common()
    {
        var http = new StubHandler();
        http.Script.Enqueue(_ => StubHandler.Json(202, new { success = true, status = "QUEUED", messageId = "m1" }));
        http.Script.Enqueue(_ => StubHandler.Json(400, new { success = false, status = "INVALID_REQUEST", message = "No common template is configured for this application." }));
        var sender = new SivaComMessageSender(new SivaComClient(new HttpClient(http), Options.Create(new SivaComOptions
        {
            BaseUrl = "https://comm.test", ClientId = "hms-web", KeyId = "k1", Secret = "test-signing-secret", TimeoutSeconds = 5,
        }), NullLogger<SivaComClient>.Instance), NullLogger<SivaComMessageSender>.Instance);

        var bill = new OutboundMessage(MessagePurpose.Bill, "", ["Ravi"]) { Document = new MessageDocument("bill-1.pdf", "%PDF-1.7"u8.ToArray()) };
        var common = new OutboundMessage(MessagePurpose.Common, "", ["Ravi", "Your report is ready."]);
        IMessageSender s = sender;
        var r = await s.SendBatchAsync([new BatchMessage("bill-0000000001", "9876543210", bill), new BatchMessage("common-000000001", "9876543210", common)]);

        Assert.True(r[0].Sent);
        Assert.False(r[1].Sent);
        Assert.Contains("No common template", r[1].Error);
        Assert.EndsWith("/api/v1/messages/documents", http.Seen[0].Request.RequestUri!.AbsolutePath);
        var body = JsonDocument.Parse(http.Seen[0].Body).RootElement;
        Assert.Equal("Bill", body.GetProperty("purpose").GetString());
        Assert.Equal(Convert.ToBase64String("%PDF-1.7"u8.ToArray()), body.GetProperty("contentBase64").GetString());
        Assert.EndsWith("/api/v1/messages/common", http.Seen[1].Request.RequestUri!.AbsolutePath);
    }
}
