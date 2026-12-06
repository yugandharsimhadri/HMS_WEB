# Sending on WhatsApp

Welcome messages and password-reset codes go out through **Meta's WhatsApp
Cloud API**. Until the `WhatsApp` section is filled in, the application falls
back to writing every message to its log, and says so at startup.

The code is finished. What remains is an account, a number, and two templates
Meta has to approve — which is days of waiting, not hours of work, so start it
before you need it.

> **This page is for `SivaCom:Enabled = false` (the default).** With SivaCom enabled HMS does
> not talk to Meta at all: the WhatsApp account, token, templates and webhook
> are configured once in SivaCom (its `docs/WHATSAPP_SETUP.md`) and shared by
> every application, and this file's `WhatsApp` section is unused. See
> PASSWORD_RESET.md, "Two modes".

---

## The one thing to understand first

A business cannot send free-form WhatsApp text to somebody who has not
messaged it in the last 24 hours. Both of our messages are business-initiated
— a welcome after signup, a code somebody asked for — so **both must be
pre-approved templates**, with the changing parts sent as numbered
parameters.

That is why the code passes `Parameters` alongside the sentence, and why
adding a new kind of message later means a new approved template rather than
new text.

---

## 1 · Accounts

1. A **Meta Business account** at business.facebook.com.
2. In **Meta for Developers**, create an app of type *Business* and add the
   **WhatsApp** product.
3. Business verification — documents proving the business is real. This is
   the slow part; begin it first.

You get a free test number immediately, which can only message up to five
numbers you list by hand. Fine for testing, useless for clinics: for real use,
add your own number in **WhatsApp Manager**. A number already registered on
the normal WhatsApp app must be deleted from it first, and that is not
reversible for that number.

## 2 · Two values the app needs

From **WhatsApp → API Setup**:

- **Phone number ID** — a long number beside your sender, *not* the phone
  number itself.
- **Access token** — the token shown there first lasts **24 hours**. Create a
  **System User** in Business Settings, give it access to the app, and
  generate a **permanent** token. Every "it worked yesterday" report about
  this API is this token.

## 3 · Two templates to submit

**Messaging → Message templates**, category **Utility** (not Marketing —
Utility is cheaper and is what these are).

Name `hms_welcome`, body:

```
Welcome to Sivayaan HMS, {{1}}. Your admin username is {{2}} — sign in with the password you chose. Password reset codes will come to this number.
```

Name `hms_password_reset`, body:

```
{{1}}: your Sivayaan HMS password reset code is {{2}}. It expires in {{3}} minutes. If you did not ask for it, ignore this message and tell your clinic admin.
```

The parameter order matters and is what the code sends:

| Template | {{1}} | {{2}} | {{3}} |
|---|---|---|---|
| `hms_welcome` | clinic name | username | — |
| `hms_password_reset` | clinic name | the code | minutes |

Approval usually takes minutes to a day. Rejections are almost always about
category, or about a template that looks promotional.

> **Check this before submitting `hms_password_reset`.** Meta's current
> template rules put one-time codes in the dedicated **Authentication**
> category (fixed wording, a copy-code button) and reject or re-categorise a
> Utility template that carries a code. The Local sender here sends the
> Utility shape above; if Meta refuses it, enable SivaCom, whose sender
> already sends the Authentication shape (code as body parameter and button
> parameter).

### The reminder templates

The **Send WhatsApp reminder** button on the Reminders screen sends one message
per patient on one of two Utility templates with **named** placeholders:

| Template | When | Body |
|---|---|---|
| `hms_appointment_reminder` | the patient has an appointment coming up | `Hello {{patient_name}}, this is a reminder of your appointment at {{hospital_name}} with {{doctor_name}} on {{appointment_date}} at {{appointment_time}}. Please arrive 30 minutes early. To reschedule, call {{phone_number}} during working hours.` |
| `hms_followup_reminder` | anything else: the doctor's follow-up date, a revisit, vaccines due | `Hello {{patient_name}}, your follow-up visit at {{hospital_name}} is due on {{followup_date}}. Please call {{phone_number}} to book an appointment. Thank you.` |

Values HMS fills in: the patient's name; the clinic name and phone from
**Settings → Clinic** (the registered name until that is filled in; *our clinic
number* if no phone is set); the doctor as `Dr. Priya Nair`; dates as
`Mon, 30 Nov 2026` and times as `10:30 AM`.

The list has one row per patient, so a patient with several things due gets
**one** message: the appointment template when an appointment is coming up,
otherwise the follow-up template dated by the first thing due from today
(something overdue is due today). Vaccine names are not in the message - the
follow-up template has no place for them.

Vaccine doses appear on the Reminders list when Pediatrics is on, for
children with a date of birth on file, from the clinic's Vaccine Master; a
dose leaves the list once it is recorded as given.

Named placeholders must be sent with their names, so the configuration lists
them (`ReminderParameterNames` and `AppointmentReminderParameterNames`, below;
with SivaCom, `Templates.Reminder` and `Templates.AppointmentReminder` in
SivaCom's file).

How the button behaves:

- Tick rows (or **Tick all not reminded**) and press it once: every ticked
  patient is sent the template in one go. Through SivaCom that is one request
  per 100 patients for each template.
- Each row gets its own answer — sent, no phone number, already sent today,
  or failed with the reason — and every row sent is marked **WhatsApp sent**
  with the time.
- A patient is not messaged twice for the same reminder on the same day,
  however often the button is pressed.
- It sends only when WhatsApp is on for the solution and for the clinic
  (platform console), and the clinic has chosen **Reminders on WhatsApp**
  (Settings → Features). Otherwise the button is greyed out with the reason.

### Bills, prescriptions and the appointment welcome

Three more Utility templates:

| Name | Header | Body |
|---|---|---|
| `hms_bill_generated` | **Document** (PDF) | `Hello {{patient_name}}, bill {{bill_number}} dated {{bill_date}} has been generated at {{hospital_name}}. The amount is Rs. {{amount}}. Please contact the billing desk on {{phone_number}} for any questions.` |
| `hms_prescription_ready` | **Document** (PDF) | `Hello {{patient_name}}, your prescription from your visit to {{hospital_name}} on {{visit_date}} with {{doctor_name}} is ready. Please collect it at the pharmacy or call {{phone_number}} for help.` |
| `common` | none | `Hello {{1}}, {{2}} Thank you, Sivayaan Technologies.` - numbered: patient name, the welcome |

Every bill and receipt (OPD receipt, pharmacy, diagnostic, procedure, dental,
IP bill and IP receipt) uses `hms_bill_generated`: its number, its date
(`6 Dec 2026`), and the amount after any concession as `1,250.00`. A
pharmacy bill is sent in the pharmacy's name and phone (Settings → Pharmacy),
everything else in the clinic's. A prescription names the visit date and the
doctor.

The bill or prescription goes as the PDF the print button opens - the same
document, built from what was saved. It is uploaded to WhatsApp's own media
store and the template's header names it by id, so no patient document is ever
on a public link.

Who decides what is sent:

| Level | Where | Switches |
|---|---|---|
| Solution | `Messaging:WhatsAppEnabled` | everything |
| Clinic, by platform support | Platform console → Clinics & licences → WhatsApp | everything for that clinic |
| Clinic, by its own admin | Settings → Features → WhatsApp | **Bills**, **Prescriptions**, **Reminders**, **Welcome on booking** - each off until chosen |

Where the buttons are, once switched on:

- **Prescription** - *Save & send on WhatsApp* on the consultation, *WhatsApp Rx* on the OPD queue and in the patient's visit history.
- **Bills and receipts** - *Send on WhatsApp* beside the print/reprint of the
  OPD receipt, pharmacy bill (registered patients only - a walk-in sale has no
  number), diagnostic bill, procedure bill, dental receipt, IP bill and IP
  receipt, and in the patient's history.
- **Appointment welcome** - on the `common` template, worded by HMS and never
  typed by staff: *Hello Ravi Kumar, Welcome to Sunrise Clinic. Your appointment
  with Dr. Priya Nair is booked for Sat, 5 Dec 2026 at 10:30 AM. Thank you,
  Sivayaan Technologies.* With **Welcome on booking** chosen it goes out by
  itself when the appointment is booked (a failed welcome never stops the
  booking; the booking screen says what happened). Without it, Appointments →
  the day's list → *WhatsApp welcome* sends it with one click, and *Resend
  welcome* sends it again. Needs only WhatsApp on for the clinic.

Every message goes to the phone number on the patient's record; the screen
says plainly when there is none. Each send is written to the main log (who
sent what kind of document, and whether it went).

## 4 · Configuration

`appsettings.Local.json` on a developer machine, `appsettings.Production.json`
on the server — both git-ignored, and this section holds a token that can send
messages as your business:

```json
{
  "WhatsApp": {
    "AccessToken": "EAAG...the permanent system-user token...",
    "PhoneNumberId": "123456789012345",
    "WelcomeTemplate": "hms_welcome",
    "ResetCodeTemplate": "hms_password_reset",
    "ReminderTemplate": "hms_followup_reminder",
    "ReminderParameterNames": "patient_name,hospital_name,followup_date,phone_number",
    "AppointmentReminderTemplate": "hms_appointment_reminder",
    "AppointmentReminderParameterNames": "patient_name,hospital_name,doctor_name,appointment_date,appointment_time,phone_number",
    "CommonTemplate": "common",
    "BillTemplate": "hms_bill_generated",
    "BillParameterNames": "patient_name,bill_number,bill_date,hospital_name,amount,phone_number",
    "PrescriptionTemplate": "hms_prescription_ready",
    "PrescriptionParameterNames": "patient_name,hospital_name,visit_date,doctor_name,phone_number",
    "LanguageCode": "en",
    "DefaultCountryCode": "91"
  }
}
```

`DefaultCountryCode` is prepended when somebody typed a bare national number
— "98765 43210" becomes "919876543210". Leave it empty and such numbers are
refused rather than guessed at, because guessing sends a clinic's reset codes
to whoever in another country holds those digits.

`LanguageCode` must match what the template was approved in exactly: `en` and
`en_US` are different templates to Meta, and a mismatch fails at send time.

Restart the API. The startup warning about messages going to the log
disappears when the section is read.

---

## Was it sent? Reading the two messages logs

Every reminder, bill, prescription and welcome leaves one line in
HMS's `logs\messages-<date>.log`, and - with SivaCom - its story continues in
SivaCom's `logs\messages-<date>.log` under the **same message id**. Numbers
are masked to their last four digits; no PDF, code or message text beyond the
counts is written.

HMS (`messages-<date>.log`):

```
[INF] WhatsApp OpdReceipt receipt-RCP00001.pdf (41 KB) to ******3210 for clinic sunrise by admin@sunrise: queued at SivaCom as message 01a2329f-5303-... [bill-5d70...]
[INF] WhatsApp reminder (Appointment, due 2026-12-02) to ******3210: queued at SivaCom as message 01a2329f-55b0-... [reminder-f826...]
[INF] WhatsApp welcome for APT00012 to ******3210 for clinic sunrise by admin@sunrise: queued at SivaCom as message 01a2329f-53be-...
[WRN] WhatsApp Prescription <visit id> by admin@sunrise: NOT SENT - Token 1 has no prescription yet.
[WRN] WhatsApp reminder (Appointment, due 2026-12-02) to ******3210: NOT SENT - SivaCom is busy - try again in a minute.
```

Search SivaCom's messages log for that message id:

```
[INF] hms-web Bill bill-5d70...: PDF receipt-RCP00001.pdf (41 KB) -> QUEUED message 01a2329f-5303-...
[INF] Sending message 01a2329f-5303-... (Bill, template bill/en, 1 parameter(s), PDF receipt-RCP00001.pdf 41 KB) to 91******3210 via whatsapp-cloud, attempt 1 of 5.
[INF] Message 01a2329f-5303-... accepted by whatsapp-cloud as wamid.HBg...: SUBMITTED.
[INF] Message 01a2329f-5303-... (Bill): WhatsApp reported Delivered. Now Delivered.      <- from Meta's webhook
[ERR] Message 01a2329f-5303-... (Bill) FAILED on attempt 1: WhatsApp 400 (#132001) Template name does not exist
```

So: **queued** in HMS means SivaCom has it; **accepted** in SivaCom means
WhatsApp took it; **Delivered / Read** (webhook) means it reached the phone.
The SivaCom dashboard's Messages page shows the same per message. Without
SivaCom, HMS's line says `accepted by WhatsApp`, or - with no WhatsApp
settings at all - `written to the log only, NOT delivered`.

## Checking it works

Register a clinic with your own number, or press **Forgot password**. Then
read the API log:

- `WhatsApp accepted a Welcome message` — Meta took it. The id in that line is
  what a delivery webhook would report against later.
- `WhatsApp refused a ... message (400)` — the response body is logged
  verbatim. The three that actually happen:

| Meta says | It means |
|---|---|
| `(#132001) Template name does not exist` | name or `LanguageCode` does not match an approved template |
| `(#190) Access token has expired` | still using the 24-hour token; make a permanent one |
| `(#131030) Recipient not in allowed list` | still on the test number, which only messages numbers you listed |

- `is not a number WhatsApp can use` — the stored number has no country code
  and none is configured.

---

## What this does not do yet

- **No delivery receipts (SivaCom disabled).** The app knows Meta accepted a
  message, not that a phone received it. With SivaCom enabled there are: SivaCom
  receives Meta's webhook and shows sent/delivered/read per message.
- **No SMS fallback.** A number that has never used WhatsApp simply fails, and
  that person asks an admin. Adding SMS is another `IMessageSender`.
- **Utility templates, not Authentication.** See the note in §3.
