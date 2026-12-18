# Twinkle Children's Hospital

## User guide

For the front desk, the doctor, and the pharmacy counter.

Every screenshot is taken from the running application. To refresh them all after
a change, run the one test that produces them:

```bash
dotnet test tests/Pharma.UiTests --filter ScreenshotCapture
```

---

## Contents

**Getting started**
1. [The window](#1-the-window)
2. [Settings — set this up first](#2-settings--set-this-up-first)

**The OPD desk**
3. [The OPD screen](#3-the-opd-screen)
4. [Booking a visit](#4-booking-a-visit)
5. [Taking the consultation fee](#5-taking-the-consultation-fee)
6. [The consultation](#6-the-consultation)

**The pharmacy**
7. [Medicines — the catalogue](#7-medicines--the-catalogue)
8. [Inventory — what is on the shelf](#8-inventory--what-is-on-the-shelf)
9. [Importing a supplier bill](#9-importing-a-supplier-bill)
10. [The pharmacy counter](#10-the-pharmacy-counter)

**The lab**
11. [Diagnostics](#11-diagnostics) — optional, switched on from Settings → Features. Includes health packages

**Everything else**
12. [Patients](#12-patients)
13. [Reports](#13-reports)
14. [Printing](#14-printing)
15. [Worked examples](#15-worked-examples)
16. [What the system will and will not do](#16-what-the-system-will-and-will-not-do)
17. [When something goes wrong](#17-when-something-goes-wrong)

**Optional specialties** — all switched on from Settings → Features
18. [The Dentist screen](#18-the-dentist-screen)
19. [Appointments](#19-appointments)
20. [Pediatrics](#20-pediatrics)
21. [Pathology Lab](#21-pathology-lab)
22. [General Master](#22-general-master) — the shared configuration behind Pediatrics and Dentist
23. [Gynecology](#23-gynecology) — antenatal care; confidential details for doctors only

**On a phone**
24. [The phone version](#24-the-phone-version) — the front desk on a phone

**[Common tasks, step by step](#common-tasks-step-by-step)** — the short version of
everything above. Start here if you just want to get through a day.

---

# Common tasks, step by step

Each task below is complete on its own. Screen-by-screen detail follows in
sections 1 to 16.

## A. Set the clinic up — once, before anything else

1. Click **Settings**.
2. **Clinic tab** — clinic name, address, phone. Tick **Registered for GST**
   only if the clinic actually is, then enter the **GSTIN**; leave it unticked
   and OPD documents print as a plain document. Click **Save Clinic details**.
3. **Pharmacy tab** — pharmacy name, address, phone, the same GST tick, the
   **drug licence number** and the **pharmacist's name**. Click **Save
   Pharmacy details**.
4. **Doctors tab** — enter the first **doctor**: name, speciality,
   registration number, usual fee. Click **Save doctor**.

You cannot book a visit until at least one doctor exists.

Switch on **Diagnostics** under the **Features** tab too, if this clinic runs
its own lab tests — see task J.

## B. Book a walk-in patient

1. Click **OPD**, then **+ New visit**. The booking form opens over the screen.
2. Type the patient's **name or phone number**. Matches appear as you type — no
   need to press Enter.
3. If they are listed, **click the right person**. If a whole family shares the
   phone, everyone on it appears — pick the child who is actually here.
4. If nobody matches, press **Enter** (or **+ New patient**) and the new-patient
   form opens. Enter **name, phone, age, sex** — and an **alternate phone** if the
   family gives a second number for reminders.
5. Choose the **doctor**, adjust **time** and **fee** if needed.
6. Type the **complaint** if you want it on the tile and the prescription.
7. Click **Book visit**. A token number is allocated.

## C. Take the consultation fee

1. On the **OPD** screen, find the patient's tile in **Waiting**.
2. Click **Fee** on the tile. A small form opens over the screen.
3. Check the **token, name, age and doctor** at the top — this is the moment to
   notice you have the wrong child.
4. The **fee** is already filled in from the booking. Change it if you are taking
   something else — a follow-up at half fee, a family concession.
5. Set **Paid by** — Cash, UPI or Card.
6. For UPI or Card, optionally note the **Transaction / reference no.** — never
   required, just handy for reconciling against the gateway or bank statement.
7. Leave **Print the receipt** ticked unless you do not want paper.
8. Click **Take fee**. It asks once more, naming the amount and the child.
   Answer **Yes**.

The badge changes to **Fee paid**. Clicking Fee twice does nothing.

**Nothing is written until you answer Yes.** Cancel at any point and no receipt
number is used up. This matters because a receipt is numbered and dated the
moment it is written — a fee taken wrongly has to be reversed on paper, so the
software makes you look at it first.

## D. See a patient and write a prescription

The consultation is three tabs: **Vitals**, **Prescription**, **Diagnosis**.

1. Click **Consult** on the patient's tile.
2. **Vitals tab** — weight, BP, temperature, height, heart rate, SpO2. All optional.
3. **Prescription tab** — for each medicine:
   - Type two letters or more into **Medicine**.
   - **Click a match** to use one you stock, or keep typing for one you do not.
   - **Type, Morning · Noon · Night, Days, Qty and Dose fill themselves in** —
     a syrup in ml by the child's age, a tablet (½ for a child, 1 for an adult),
     3 days, and the quantity. Change any of them if you want.
   - Click **Add**. To change a line already added, click **Edit** beside it,
     change it in the row, and click **Update**.
4. **Diagnosis tab** — complaint, diagnosis, advice, a review date if there is
   one, and, if the **Diagnostics** module is switched on, any lab tests the
   patient needs. Search or type a test and click **Add** to put it on the
   list — this does not bill anything; it is picked up later at the
   Diagnostics desk. See [section 11](#11-diagnostics).
5. Click **Save & complete**. The tile moves to **Completed**.

Opened the consultation on the wrong token? **Back to waiting**, beside **Close**,
sends the patient back to Waiting and frees the doctor (save or clear anything typed
first).

The consultation covers the whole window while it is open, and the rest of the
app waits behind it. Nothing else can be started until you leave, so a
consultation cannot be opened and then forgotten. **Close** or the **Esc** key
leaves it; if anything has been typed and not saved you are asked first.

## E. Add a new medicine and put stock on the shelf

This is two jobs on two screens. **Medicines** is where a medicine is described,
once. **Inventory** is where stock arrives, every delivery.

**First, describe the medicine — Medicines screen**

1. Click **Medicines**, then **+ New medicine**. The form opens over the screen.
   To change one already there, select the row and click **Edit** — or just
   double-click it.
2. Enter the **brand name** as printed on the pack — *Calpol*.
3. Enter the **drug / generic name** — *Paracetamol 250mg*. Staff search by
   either, so filling both is worth the few seconds.
4. Enter the **manufacturer** and **pack size** as printed.
5. Set **Sold as** — tablet, capsule, bottle, sachet.
6. Set **Units in one pack** — `15` for a strip of fifteen, `1` for a bottle.
7. Set **GST %**, **schedule**, **rack** and **reorder level**.
8. Click **Save medicine**. The form closes — that is normal. The message
   underneath the catalogue confirms what was saved.

**Then, put stock on the shelf — Inventory screen**

9. Click **Inventory**, type the name in the search box and click **Search**.
10. Click the medicine in the list. The heading names it and says how much is
    on hand.
11. Click **Receive stock**. A form opens over the screen, headed with the
    medicine's name and what is already on the shelf.
12. Enter **batch no**, **expiry**, **packs**, any **free** packs, the **rate**
    you paid and the **MRP** printed on the pack.
13. Check the line that appears — *"20 pack(s) × 15 = 300 tablets onto the shelf"*.
14. Click **Add stock**. The form closes and the screen clears, ready for the
    next line of the delivery note.

If you are entering several medicines off one delivery note, repeat steps 9–14
for each.

**Everything clears between lines, the supplier and bill number included.** That
is deliberate. A supplier left in the box is a supplier silently attached to the
next delivery, and a wrong supplier on a batch is worse than a blank one — it is
wrong in the reconciliation report rather than merely missing from it.

## F. Load a supplier's file instead of typing it

1. Click **Inventory**, then **Import supplier bill**.
2. Choose the **supplier profile** that matches their format.
3. Click **Browse…** and pick the file. It is read immediately.
4. Type the **supplier name** — the file does not contain it.
5. Check the grid, especially **PER PACK**. `30s` reads as 30; `60ML` stays 1.
   **Type the real number for any strip.**
6. Read the notices underneath — bill date, MRP changes, anything unclear.
7. Click **Import**.

Stock is **added** to what is already there. The same bill cannot be imported
twice.

## G. Sell to someone who walks in

1. Click **Pharmacy counter**.
2. Type part of the medicine name. It filters as you type, in any case.
3. **Click the medicine** in the results.
4. Enter **How many**, and check the unit beside it says what you mean —
   *tablets* or *strips of 10*.
5. Click **Add to bill**. The search box empties and the medicine is let go of —
   the line is on the bill, so start the next one by typing its name.
6. Repeat 2–5 for each medicine. The bill builds up; only the search clears.
7. Leave the customer as **Guest**, or type their name.
8. Choose **Payment**. For UPI or Card, optionally note the **Transaction /
   reference no.**
9. Click **Save & print bill**.

## H. Sell part of a strip

Exactly as task G. Nine tablets out of a strip of ten is **`9`** with the unit
on **tablets** — the bill line then reads `0 × 10 TAB + 9 tablets` so you can
see what to hand over.

The price is proportional: a strip of ten at ₹120 makes each tablet ₹12, so nine
is ₹108. **A full strip always costs exactly the MRP printed on it** — the
arithmetic never drifts by a few paise.

Switch the unit to **strips of 10** and type `2` when someone wants whole
strips; it becomes 20 tablets.

> ### If the unit only offers "units"
>
> That medicine has **Units in one pack** set to 1, so the software believes one
> strip *is* one tablet — and nine tablets will be charged as nine strips.
> **Settings → Check data health** finds every medicine in that state and fixes
> them together. See task P.

## I. Dispense what a doctor prescribed

1. Click **Pharmacy counter**. The cursor is already in the **Patient** box
   (**F9** brings it back from anywhere on the screen).
2. The box lists today's OPD patients, the ones still waiting for their medicines
   first. Choose the patient with ↑ ↓ and Enter, or type their **token number**,
   **name**, **phone** or **patient number**.
3. Their prescription is put on the bill straight away: everything prescribed
   **and in stock**, with the right quantity. A visit already billed says so
   (*Billed INV00012*) and is not loaded again by itself — press **F6** only if
   you really mean to bill it twice.
4. Anything missing is named on screen — tell the parent to buy it outside.
   Add or remove medicines as usual.
5. Choose **Payment**, then **Save & print bill** (**F8**) or **Save** (**F4**).

**Without a prescription** works the same way. Choose anyone — a patient seen
today whose doctor wrote nothing, or someone found on the register by phone (the
whole family on that number is listed) — and add the medicines yourself. A
customer with no patient record: type their name and press **Enter** on
*Bill to "…" as a walk-in*, or leave the box empty for **Guest**. A bill linked
to a patient is in their history and can go to them on WhatsApp; a walk-in bill
is not.

## J. Bill a patient for a lab test

1. Turn the module on once, if it is not already: **Settings → Features →
   Diagnostics**, then **Save features**. A **Diagnostics** item appears in
   the sidebar immediately.
2. Click **Diagnostics**.
3. Search for the patient by **name or phone**, same as everywhere else — or,
   if the doctor already requested tests for them during today's
   consultation, skip straight to step 5.
4. Click **+ Add test**, tick every test wanted, **Done**.
5. **Or**, under **Or pull today's OPD test requests**, choose the visit and
   click **Load diagnostic tests** — this picks the patient and the tests
   together, in one click.
6. Adjust **Discount** if needed. **Referred by** only appears for a patient
   who did not come through this clinic's own OPD.
7. Choose **Payment**, then **Save & print bill**.

## K. Load the tests a doctor requested during consultation

The lab equivalent of task I.

1. **Diagnostics**, under **Or pull today's OPD test requests**.
2. Choose the visit — it only lists visits with tests requested and not yet
   billed.
3. Click **Load diagnostic tests**. Every test from that consultation is
   added, and the patient is selected automatically.
4. Choose **Payment**, then **Save & print bill**.

## L. Correct a stock count

1. Click **Inventory** and select the medicine.
2. Click **Correct count**. A form opens over the screen.
3. Choose the **batch**. If there is only one it is already chosen.
4. Enter the **true count** — what is actually on the shelf, in units. It starts
   at what the system currently believes, so you are changing a number rather
   than typing one from nothing.
5. Choose a **reason**: recount, breakage, expired, lost, entry error.
6. Add a **note** if it is unusual.
7. Click **Correct count**.

Every correction is recorded in **Recent corrections** at the foot of the
Inventory screen, with was, now and why.

If the medicine has nothing on the shelf, it says so rather than opening an
empty form — there is no count to put right.

The form closes afterwards and takes the batch with it. Correcting a second
batch means opening it again — which is the point: a correction made against a
batch you had forgotten was still selected writes off the wrong stock, and the
trail then says you meant to.

## M. Print something again, however long ago

1. Click **Patients** and search by name or phone.
2. Select the patient.
3. **Visits & prescriptions** tab → select the visit → **Print prescription** or
   **Print fee receipt**.
4. **Medicine bills** tab → select the bill → **Print bill**.

For a walk-in with no patient record: **Reports → Day book → Find any bill**,
search the bill number or customer name across all dates, then **Reprint**.

## N. Close the day

1. Click **Reports**.
2. Check the totals along the top — pharmacy sales, cash, UPI, fees collected.
3. **Day book** — every bill of the day.
4. **GST summary** — only if registered.
5. **Expiring soon** — return these to the distributor.
6. **Low stock** — what to order.
7. **Stock to reconcile** — anything added at the counter without a supplier
   bill. Match each to the bill when it arrives.
8. **Schedule H1 register** — keep for three years.

## O. Sell something the system says you do not have

1. At the **Pharmacy counter**, find the medicine and click it.
2. Click **Stock came in — add it**.
3. Enter **packs on the shelf** and the **MRP**. Everything else is optional.
4. Click **Add to shelf** and carry on with the bill.

It appears under **Reports → Stock to reconcile** until you match it to the
supplier bill.

## P. Put the medicine records right

Do this **once**, before you rely on the counter. It is the difference between
nine tablets costing ₹108 and costing ₹1,080.

1. Click **Settings**, then **Check data health**.
2. Read the list. Each row says what is wrong, what it will become, and what
   happens to the stock figure.
3. Leave the ticks as they are and click **Put the ticked ones right**.

| What it finds | What it means |
|---|---|
| **Pack size disagrees** | The pack says 15 but the medicine says 1 per pack, so the counter sells whole strips to anyone asking for tablets. Fixing it re-counts 59 strips as 885 tablets — the same packs on the shelf |
| **Old stock at a different pack size** | Stock received before the medicine was corrected. Re-counted to match |
| **Sold-as not set** | Quantities read "units" instead of tablets. Taken from what is printed on the pack |
| **Duplicate — fix by hand** | The same medicine twice. Press **Merge…** on the row |

Every re-count writes a line in **Inventory → Recent corrections**, so nothing
changes quietly.

> ### Before you tick a re-count, check one thing
>
> *"59 → 885"* is right **only if the 59 means 59 strips**. If it means 59 loose
> tablets, untick that row — it would multiply your stock by fifteen.

## Q. Merge a medicine that appears twice

1. **Settings → Check data health**.
2. Find the row marked **Duplicate** and click **Merge…**.
3. Confirm.

Its batches, purchases, sales and prescriptions all move to the record holding
the most stock, and the empty one is retired. Nothing is deleted.

You will not be able to create a new duplicate — the same brand, maker and pack
is refused, and you are offered the existing one instead.

## R. Sell a health package

1. Set the package up once: **Diagnostics → Packages → + New package** — name,
   price, its tests, and whether one doctor consultation is included.
2. **Diagnostics → Billing**, choose the patient.
3. In **2 · Tests**, choose the package from the dropdown beside **+ Add tests**.
   Add any other tests the patient wants as usual.
4. Choose **Payment**, then **Save** or **Save & print**.
5. When the patient sees the doctor, book the OPD visit as usual. The booking
   says *Package consultation — paid on bill …* and the fee is **0**.

## S. Send the welcome on WhatsApp

- **Automatically:** **Settings → Features → WhatsApp →** tick **Welcome on
  WhatsApp when an appointment is booked**, then **Save**. From then on every
  booking sends it, and the booking message says whether it went.
- **By hand:** **Appointments → Today's appointments**, pick the day, and click
  **WhatsApp welcome** on the row. Nothing is typed — the wording is fixed.

## T. Record an antenatal visit

1. **Gynecology**, search the patient.
2. If no pregnancy is open, fill in the **LMP** or **Due date by scan** (both
   optional) and click **Start pregnancy**.
3. **+ Add visit**, fill in whatever was measured — only the date is needed —
   and **Add visit**.
4. Tick checklist items as they are done. **Print antenatal card** gives the
   patient a copy.

## U. Put Sivayaan HMS on the desktop as an app

Once per computer. It then opens from its own icon, in its own window, with no
browser tabs or address bar, and can be pinned to the taskbar.

- **Chrome:** open the HMS site, then click the **Install** icon at the right of
  the address bar (a small monitor with a down arrow) → **Install**. Or click
  **⋮** → **Cast, save and share** → **Install page as app**.
- **Edge:** open the HMS site, then click the **App available** icon in the
  address bar → **Install**. Or click **…** → **Apps** → **Install Sivayaan HMS**.
- **Android phone (Chrome):** **⋮** → **Add to Home screen** → **Install**.
- **iPhone (Safari):** **Share** → **Add to Home Screen**.

Every update to HMS appears in the installed app as soon as it is opened —
there is nothing to reinstall. To remove it, open the app, click **⋮** at the
top → **Uninstall Sivayaan HMS**. The app needs the internet: without it you
see a *You're offline* page with **Try again**, never an old copy of a bill or a
queue.

## V. Order lab tests from the Dentist screen

Needs **Pathology Lab** switched on (Settings → Features) and an open dental case.

1. **Dentist**, search the patient, then the **Lab tests** tab → **Order tests**
   (or **Order tests** on the medical alerts strip).
2. Choose the **case** to bill on and **Requested by**.
3. **Add a test** — each one becomes a row — or **Or a panel** for a package set
   up in Masters (charged at the package price). **Remove** takes a row off.
4. Add a **note for the lab** if needed, then **Send to lab**.

The charge goes on the dental case and is paid on the dental bill — never at the
lab counter. The lab sees the order under **Waiting for the lab**, collects the
sample, enters and verifies results. Results appear on the Dentist's **Lab
tests** tab once verified, with values out of range in red; the tab shows how
many are new. Tests can be cancelled only until the sample is collected.

## W. Cancel something — and see every cancellation

Every cancel — an appointment, an OPD token, an admission, an IP bill, a dental
case, a procedure taken off a case, dental lab tests, dental lab work, an
overdue vaccine reminder skipped — asks
**why**. The box is required; nothing is cancelled without a reason.

- Cancelling a dental case that has lab tests ordered lists them: tests not yet
  sampled are cancelled with the case (their charge comes off); tests the lab has
  started stay on the case. Taking one procedure off lets you choose whether to
  cancel the unsampled tests too.
- **Reports → Cancellations**, pick the dates: every cancellation with when,
  which screen, what, the patient, the amount taken off, the reason and who did
  it. Export to Excel or PDF like any report.

## X. Put the queue on the waiting-room television

So the room can see whose token is being seen and how many are still waiting,
without anybody having to ask at the desk.

**The usual way — a second tab on the reception PC**

1. Plug the television into the PC and set Windows to **Extend these displays**
   (Windows key + P → *Extend*).
2. On **OPD Queue**, click **Waiting-room screen ↗**. It opens in a new tab.
3. Drag that tab out into its own window, push the window onto the television,
   and click **Full screen** in its bottom corner.
4. Carry on working in the first tab. The board updates itself every few
   seconds; nobody has to touch it again.

The board shows the clinic's name and the time, then for each doctor: the token
**now being seen** with the patient's name, the **next** five tokens, and how
many are waiting altogether. With more than one doctor working, a small box in
the bottom corner can hold the board to just one of them — move the mouse to
bring the controls back. **It never shows a phone number, a date of birth, an
age, a fee or who is signed in.**

If the reception PC's session ends (nobody has signed in for eight hours), the
television says *Display paused* instead of showing a password box. Sign in at
the desk as usual and the board comes back by itself.

**The other way — a television with its own stick or smart TV**

Only if the television is not driven by the reception PC. **Admin only**:

1. **Settings → Features**, scroll to **Waiting-room screen**.
2. Switch on **Let a television show the board without signing in**.
3. **Copy address**, and open that address on the television's own browser.
   Bookmark it, or set it as the browser's start page so it comes up after a
   power cut.

That address needs no password. It shows the same board and nothing else — no
patient record can be opened from it — but treat it as a screen you have put on
a wall, not as a login: anybody with the address sees the token board. If a
television is lost, replaced or the address gets out, click **New address**:
every old address stops working at once, and you set the television up again
with the new one.

Switching the box back off closes every such address. It does not affect the
second-tab way above, which needs none of this.

---

# 1. The window

Screens down the left. The one you are on is highlighted. **Dashboard** is
what opens first.

| Button | What it is for |
|---|---|
| **Dashboard** | Today at a glance — see below |
| **OPD** | The day's queue. Book visits, take fees, open consultations |
| **Patients** | Everyone ever registered, with their whole history |
| **Pharmacy counter** | Selling medicines |
| **Medicines** | The catalogue — what each medicine *is*. Set up once |
| **Inventory** | Stock — what is on the shelf. Receiving, batches, corrections |
| **Reports** | End of day, GST, expiry, low stock |
| **Diagnostics** | Lab test billing. Only shown once switched on — [section 11](#11-diagnostics) |
| **Settings** | Clinic details, doctors, screen layout, optional modules |

**The patient you chose stays chosen** when you move between **Patients**,
**Diagnostics**, **Pediatrics**, **Gynecology**, **Dentist** and **Pathology
Lab** — no need to search for the same person again. Their name shows at the
top with **Change patient** beside it; click that to choose someone else. The
OPD queue and the pharmacy counter do not carry the patient: theirs is always
the next person in the line.

The optional screens — **Appointments**, **Reminders**, **Diagnostics**,
**Pediatrics**, **Gynecology**, **Dentist**, **Pathology Lab**, **In-patients** —
appear in the menu once switched on under **Settings → Features**.

## The side menu

The menu shows each screen's **name beside its icon**, or folds down to the icons
alone to give the screen more room. Switch between the two with **Collapse menu**
(or **Expand menu** when folded) at the foot of the menu, or **Ctrl+B** from
anywhere. Each computer remembers its own choice. A wide screen starts with the
names showing; a tablet or a narrow window starts folded.

## The Dashboard

![Dashboard](images/dashboard.png)

The landing screen — a five-second read of how the day is going, not another
place to do work. Every figure on it already has a real screen behind it for
the detail.

| Card | Shows |
|---|---|
| The four tiles | Patients today, how many are in queue right now, revenue today, and medicines running low — each against yesterday where that means anything |
| **Revenue trend** | One line per department — OPD, Pharmacy, Diagnostics — over the last 14 days, all three drawn to the same scale so they are honestly comparable |
| **Today's revenue split** | The same three departments, as a proportion of today's collection |
| **Recent activity** | The day's OPD fees, pharmacy bills and diagnostic bills, newest first |
| **Low stock** | The five medicines closest to running out |

The Diagnostics line, slice and legend entry only appear once that module is
switched on.

**Medicines and Inventory are deliberately separate.** Describing a medicine is
a one-off job usually done by whoever sets the shop up; receiving stock happens
every delivery and is done at the counter. Keeping them apart means neither
screen is crowded with the other's fields.

The application opens **maximised**, filling the screen. The screens it runs on
are small, and every pixel spent on desktop around the edge is a pixel not spent
on the queue.

## Forms open over the screen

Anything you fill in opens **over** the screen you were on, greyed out behind it,
and the rest of the app waits until you are done:

- Booking a visit, and taking the fee
- Adding or editing a patient
- Adding or editing a medicine
- Receiving stock, and correcting a count
- The consultation, importing a supplier bill, a print preview

This is on purpose, and it is worth knowing why. These used to be columns down
the right-hand side of each screen, permanently there and never empty. On a
small screen that meant scrolling to reach the Save button — and a form you
scroll to save is one people abandon half-filled. Worse, a column that is never
empty always has *something* in it from the last time, which is how a patient
gets saved on top of another one.

A form over the screen is opened for one job and taken away when that job is
done. **Cancel**, or the **Esc** key, closes it and writes nothing.

Every form where something is typed has **Clear** and **Cancel** side by side at
the bottom, always in that order:

- **Clear** puts the form back the way it opened — empty for something new, the
  saved values for something being edited — and keeps it open.
- **Cancel** closes it without saving.

That is also why the lists behind them now have the whole window: the catalogue,
the register and the stock list are no longer sharing it with a form.

The heading of every screen shows the screen name and a one-line summary
underneath — for example *"2 waiting · 1 completed · Sun, 26 Jul"*.

At the bottom left it reminds you where the data lives and that a backup is taken
each day the application is opened. Under that is who built the software and
which version you are running:

> Developed by Sivayaan Technologies
> Version 1.0.0.4

Read that version number out if you ever ring for help — it says which build of
the software you have, which is the first thing anyone helping you needs to
know. It is on screen whatever page you are on, so nobody has to go looking
for it.

## Screens clear themselves when the job is done

Whenever you finish something — save a patient, save a medicine, add a line to
a bill, put stock on the shelf — the screen empties itself, **including the
search box**, and the message underneath tells you what was saved.

This is deliberate and it matters. A form that still holds the last record is
not ready for the next one: typing the next patient's name into it and pressing
Save would change the person you just entered instead of adding anybody. The
same at the counter — the medicine you just billed would still be selected, and
pressing Add again would re-do the line you already have.

So after every save you start from a clean screen. If you want to look at what
you just saved, search for it again; it is there.

For the forms that open over the screen, "clear" means the form has **gone**,
taking everything typed into it. There is nothing left behind to be saved by
accident, because the next one gets a fresh form.

**Nothing carries over between deliveries either** — not the supplier, not the
bill number. Those two used to stay, on the reasoning that one delivery note
covers many medicines. In use that was the wrong trade: a supplier left in the
box is a supplier silently attached to the next delivery, and a wrong supplier on
a batch is worse than a blank one.

---

# 2. Settings — set this up first

Everything here prints on your bills, receipts and prescriptions. Six tabs:
**General**, **Clinic**, **Pharmacy**, **Doctors**, **Reports**, **Features**.

![Settings](images/settings.png)

## General

Not who the clinic or pharmacy is — that is the Clinic and Pharmacy tabs. This
tab is how the software behaves, plus housekeeping.

| Control | What it does |
|---|---|
| **OPD queue layout** | `Tiles` or `Rows` — see [section 3](#choosing-tiles-or-rows) |
| **Appearance** | `Light` or `Dark`. Changes immediately; **Save general settings** makes it stick for next time |
| **Check data health** | Finds medicines whose pack size and units-per-pack disagree, and puts them right — see task P |
| **Back up now** | An extra backup beyond the automatic daily one. Shows where backups are kept and when the last one ran |
| **Database file**, **Activity log** | Exact paths, with an **Open log folder** button. You need these only when reporting a problem |
| **Licence** | What you are licensed for, and how long is left on it |

Printed bills, receipts and prescriptions are always black on white whatever
you choose for Appearance. Paper is paper.

![The dark theme](images/counter-dark.png)

## Clinic

Everything printed on an OPD prescription and fee receipt.

| Control | What to enter |
|---|---|
| **Clinic name** | Printed largest, at the top of every OPD document |
| **Address line 1 / 2**, **Phone** | Under the name |
| **Registered for GST** | Off by default — see below |
| **GSTIN** | Only enabled when registered |
| **Consulting hours** | When the doctor sits, morning and evening. See below |
| **Footer / disclaimer** | Free text at the bottom of a prescription, e.g. "Get well soon" |
| **Save Clinic details** | New documents use it immediately |

### Consulting hours

Most clinics run two sittings with the afternoon off. Set the hours here and the
OPD screen can show one sitting at a time:

```
Morning   10:00  to  13:00
Evening   16:00  to  20:00
```

Use the 24-hour clock. The line underneath reads the four boxes back as a
sentence, so a typo is caught before it is saved rather than the next time
somebody wonders where the queue went. The end of a sitting is **exclusive** — a
morning ending at 13:00 does not also claim the one o'clock patient.

These are only a filter on the OPD screen. Nothing stops you booking a visit
outside them, and a visit booked outside both sittings still shows on **Full
day** — see [section 3](#3-the-opd-screen).

> The application works with these blank — the GSTIN line simply does not print.
> Fill them in before you issue a real bill to a customer.

> ### Registered for GST, or not
>
> This one setting changes what your bills legally are.
>
> | | Registered **off** | Registered **on** |
> |---|---|---|
> | Bill is headed | `INVOICE` | `TAX INVOICE` |
> | GSTIN printed | no | yes |
> | GST charged | **none** | extracted from the MRP |
> | GST column and summary | hidden | shown |
>
> It is **off by default on purpose**. Issuing a document headed "tax invoice",
> with a GSTIN on it, when you are not registered is a false statement — so
> switching it on has to be a deliberate act.
>
> Turning it on later does not rewrite old bills. Each bill remembers what it was
> when it was issued, so a reprint always shows what the customer was given.

## Pharmacy

Everything printed on a medicine bill.

| Control | What to enter |
|---|---|
| **Pharmacy name** | Printed largest, at the top of every pharmacy bill |
| **Address line 1 / 2**, **Phone** | Under the name |
| **Registered for GST** | Off by default — same rule as the Clinic tab, see above |
| **GSTIN** | Only enabled when registered |
| **Drug licence no** | Your 20B/21B number. **Required on a chemist's bill** |
| **Pharmacist** | Printed at the foot of the bill |
| **Footer / disclaimer** | Free text at the bottom of a bill |
| **Save Pharmacy details** | New bills use it immediately |

## Doctors

| Control | What it does |
|---|---|
| **List** | Every doctor. Click one to edit it |
| **Name** | Appears as an OPD tab and on the prescription |
| **Specialities** | Ticked from the clinic's **speciality list** (below) — never typed. **One or more**: a doctor may be, say, both General Physician and Gynecology & Obstetrics. At least one is needed; a new doctor starts with **General Physician** ticked. All of them print under the doctor's name on the prescription and on the fee receipt, in the list's order |
| **Registration no** | Printed on the prescription. Required on a real one |
| **Phone (optional)** | Not printed |
| **Default consultation fee** | Fills in automatically when booking for this doctor |
| **Save doctor** | Saves the one being edited, then clears the form |
| **Clear** | Empties the form. Saved doctors are unchanged |
| **+ New doctor** | Clears the form to add another |

**At least one doctor is needed before any visit can be booked.**

### Specialities

Under the doctor list. A doctor's specialities are chosen from here, so they are spelt
the same way everywhere and the software can rely on it — later features can
work differently for a gynecologist or a pediatrician.

| Control | What it does |
|---|---|
| **The list** | Starts with General Physician, Pediatrics, Gynecology & Obstetrics, Dentistry, Orthopedics, Dermatology, ENT, Ophthalmology, Cardiology, General Surgery, Neurology and Physiotherapy, then, A–Z: Anesthesiology, Audiology & Speech Therapy, Ayurveda, Cardiothoracic & Vascular Surgery, Clinical Psychology, Critical Care Medicine, Diabetology, Dietetics & Nutrition, Emergency Medicine, Endocrinology, Endodontics, Family Medicine, Gastroenterology, Geriatrics, Hematology, Hepatology, Homeopathy, Infectious Diseases, Internal Medicine, Medical Oncology, Neonatology, Nephrology, Neurosurgery, Nuclear Medicine, Optometry, Oral & Maxillofacial Surgery, Orthodontics, Pain Medicine, Pathology, Pediatric Dentistry, Pediatric Surgery, Periodontics, Physical Medicine & Rehabilitation, Plastic & Reconstructive Surgery, Prosthodontics, Psychiatry, Pulmonology, Radiation Oncology, Radiology, Reproductive Medicine & IVF, Rheumatology, Sports Medicine, Surgical Gastroenterology, Surgical Oncology and Urology — 57 in all, every one **Built in**. Switch off the ones the clinic does not have; type in the doctor's speciality box to find one quickly. A speciality the clinic had already added itself under the same name is kept as it is, not listed twice |
| **+ Add speciality** | Adds one the clinic needs that is not listed — **Added by the clinic** |
| **Rename** | Changes the name, and every doctor who has it shows the new name. A built-in speciality is still recognised as what it is, whatever it is called |
| **Switch off / Switch on** | A switched-off speciality is no longer offered for a doctor; doctors who already have it keep it. **General Physician** is the default and cannot be switched off |

Every doctor already on file when the speciality list arrived was set to
**General Physician** — their old typed speciality was replaced. Change each one
to the right speciality here.

## Reports — document branding

Despite the name, this tab is about how documents look, not the Reports
screen. It is the shared branding behind every prescription, receipt and
bill.

| Control | What it does |
|---|---|
| **Header** | Whether the clinic's name, address, phone and logo print at the top of every document. Turn it **off** if you print on your own pre-printed letterhead paper, or the identity prints twice. The space is left blank for it, so nothing below moves; the document's own title ("CASH RECEIPT") still prints. On a **pathology report** the footer goes too — the clinic's line, the page number and the print time — and the bottom 3.5 cm of every page stays clear for the address printed on your paper. On by default |
| **Lab report format** | Which layout a pathology report prints in. **Format A** is the original: the patient, the sample and who referred them in three boxes, abnormal results in red with an **H** or an **L**, and a summary of every abnormal result below the readings. **Format B** is the sheet most reference laboratories here send out: each test under a centred `DEPARTMENT OF ...` heading, the reference range in the last column, a barcode and a QR code of the order number, a tall band at the top left clear for pre-printed letterhead, and an out-of-range value simply in **bold** — no letter and no colour. Only the report changes; the lab receipt prints the same either way. Format A by default |
| **Logo** | Printed at the left of the header, beside the clinic or pharmacy name. PNG or JPEG, under 1 MB, wide rather than square works best. No logo prints the name centred in text only |
| **Upload logo** / **Remove logo** | |
| **Bottom message** | Printed at the foot of every document — a returns policy, a thank-you |
| **Save document branding** | |

## Features

Which parts of the software this clinic actually uses. A module that is off
stays out of the sidebar, Reports and everywhere else until it is switched
on here — not just hidden. **At least one module has to stay on.**

![Settings — Features, explained](images/settings-features-annotated.png)

| | Control | What it does |
|---|---|---|
| 1 | **OPD** | The walk-in queue, consultation, prescription and fee receipt. On by default — a dentist- or pediatrician-only clinic is the one that turns this off |
| 2 | **Appointments** | Adds **Appointments**: book ahead, check in against today's list, cancel or reschedule, and reminders — [section 19](#19-appointments) |
| 3 | **Pediatrics** | Adds **Pediatrics**: vaccine master, vaccination and growth history, procedure billing — [section 20](#20-pediatrics) |
| 4 | **Dentist** | Adds **Dentist**: cases billed and paid across however many sittings they take — [section 18](#18-the-dentist-screen) |
| 5 | **Pathology Lab** | Adds **Pathology Lab**: analyte and report masters with reference ranges, orders, result entry — [section 21](#21-pathology-lab) |
| — | **Gynecology** | Adds **Gynecology**: background, pregnancies, antenatal visits, the checklist and the antenatal card — [section 23](#23-gynecology). Every login uses it; the confidential details are for Doctor and Admin logins only |
| 6 | **Save features** | Applies immediately. Every nav button appears or disappears without a restart |

Not pictured above: **Pharmacy** (counter sale, medicines, inventory — on by
default, same reason as OPD) and **Diagnostics — lab test billing** (adds
**Diagnostics**: a test master and diagnostic billing — [section 11](#11-diagnostics)),
both further up the same list.

### Waiting-room screen

At the bottom of this tab, for **Admin** logins only. This box is needed only
when the waiting-room television is driven by its own stick or smart TV rather
than by the reception PC — the ordinary way of putting the queue on a television
is one click on the OPD screen and needs nothing here. See
[task X](#x-put-the-queue-on-the-waiting-room-television).

### WhatsApp

Further down the same page. Each choice is off until ticked, and none of them
sends anything until platform support has switched WhatsApp on for the clinic
— the page says so when it is not.

| Choice | What it adds |
|---|---|
| **Bills on WhatsApp** | A **Send on WhatsApp** button beside every bill and receipt — the same PDF the print button opens |
| **Prescriptions on WhatsApp** | The same beside the prescription print |
| **Reminders on WhatsApp** | **Send WhatsApp reminder** on the **Reminders** screen (menu) |
| **Welcome on WhatsApp when an appointment is booked** | The welcome goes out by itself on every booking. Off, the desk can still send it with one click — [section 19](#19-appointments) |

### Festive decorations

Below WhatsApp. **Decorate the screens for festivals** is ticked by default. When Sivayaan
schedules a festival (Christmas, Sankranthi), the screens take on its colours, the header shows a
greeting and a line of lights, and a picture appears in empty space at the bottom of a screen;
the waiting-room television shows the lights and the greeting. Nothing you use is covered and no
screen gets smaller - on a full screen there is simply no picture. Nothing printed changes.
Untick it and **Save features** to keep the usual look for the whole clinic.

Anyone who prefers the usual look on their own computer can press **Ctrl K** and choose **Hide
the festive decorations** (**Show the festive decorations** brings them back). It is remembered
on that computer only.

### Concession limits

Below that, one block per kind of bill that is switched on — OPD fee,
Pharmacy bill, Diagnostics bill, Lab bill, Procedure bill, Dental case, IP bill —
each with two boxes:

| Box | What it does |
|---|---|
| **Limit** | The most concession that bill may carry, as a percentage of it. **0** means only an Admin can give one; an Admin may always give more |
| **Starts at** | The concession every new bill of that kind already has filled in, with the reason **Standard concession 10%** (or whatever the figure is). The counter can change the amount, change the reason or clear it to 0; **Clear** on the bill puts it back. It follows the bill as lines are added. **0** fills in nothing |

**Starts at** cannot be more than **Limit** — Save says so — or every bill would
open already over the limit for anyone but an Admin. A bill opened again for
editing keeps its own concession; the dental case shows the standard one filled
in until **Set concession** is pressed.


Every message goes to the phone number on the patient's record.

Pediatrics and Dentist share a **Vaccine Master** and a **Procedure Master**
— see [General Master](#22-general-master) — rather than each keeping its
own separate copy.

## Security

Off by default. Switching **Require sign-in** on asks everyone to sign in
the next time the application is started, and records who did what against
every bill, prescription and record from then on. The default **Admin**
account can always sign in, whatever else here says.

![Settings — Security, explained](images/settings-security-annotated.png)

| | Control | What it does |
|---|---|---|
| 1 | **Require sign-in** | Off by default — every user is treated as one shared front desk until this is on |
| 2 | **+ New user** | Admin creates the rest — Doctor, Pharmacy, Diagnosis and Reception accounts (see *Staff roles* below) |

### Staff roles

The role is chosen when a login is made in **Settings → Staff logins**.

| Role | What the login can open |
|---|---|
| **Admin** | Everything, including Settings and the staff logins |
| **Doctor** | Every screen; the only role besides Admin that sees past consultations, confidential gynecology details and lab results outside the lab |
| **Pharmacy** | Every screen; meant for the counter, medicines and stock |
| **Diagnosis** | Every screen; sees lab results, as the lab does |
| **Reception** | The front desk only — **OPD Queue** (book a visit, mark arrived and completed, take the fee, the waiting-room screen), **Appointments** and **Patients** (register, edit, and a patient's visits and bills). Nothing else is in the menu, and the server refuses anything else even if its address is typed in |

A Reception login has no **Consult** or **Edit Rx** button on the queue — the
consultation is the doctor's. It can print the fee receipt, the token slip, the
blank prescription pad, an appointment slip, and a patient's pharmacy and
diagnostics bills, and send those on WhatsApp.

A new user is asked to change their password on first sign-in. Signing in
adds a **logged in as** name and a **Log out** button to the bottom of the
sidebar; signing out returns to the sign-in screen without closing the
application.

---

# 3. The OPD screen

![OPD queue](images/opd-tiles.png)

## Top row

| Control | What it does |
|---|---|
| **All doctors** tab | Shows every patient in the clinic |
| **Doctor tabs** | One per doctor. Shows only their patients |
| **Sitting** | `Full day`, `Morning` or `Evening`. See below |
| **+ New visit** | Opens the booking form over the screen |
| **Date** | Which day you are looking at. Defaults to today |

The doctor is a tab rather than a column on each patient, which is why the tiles
stay small.

## Morning, evening or the full day

Doctors sit mornings and evenings with the afternoon off, so *"who is left this
evening"* is usually the real question. The picker narrows both columns to one
sitting; the hours come from **Settings → Consulting hours**.

The heading then names the sitting and its hours:

> 3 waiting · 1 completed · Fri, 31 Jul · **Morning sitting, 10:00 to 13:00**

**It tells you when it is hiding somebody.** A visit booked at two in the
afternoon belongs to neither sitting, so on **Evening** the heading reads:

> 0 waiting · 0 completed · Fri, 31 Jul · Evening sitting, 16:00 to 20:00 ·
> **1 more today outside these hours**

Switch to **Full day** and everybody is there. Full day is how the screen starts,
and it hides nobody — so if a patient seems to have vanished, that is the first
thing to check.

## The two columns

**Waiting** — everyone still to be seen. **Completed** — everyone finished.

A patient moves from one to the other and can be moved back.

## What a waiting tile shows

| On the tile | Meaning |
|---|---|
| Token, e.g. `DRAK-1` | **Token number** — what you call out. Each doctor has their own numbering every day, starting from 1, with the doctor's prefix in front (set on the doctor under **Settings → Doctors**; taken from their initials when left empty) |
| Name | The patient |
| `4F · 08:55` | Age, sex, and the time they were booked |
| Grey line | What they came in with |
| `Fee paid` / `Fee due` | Green if the consultation fee is taken, amber if not |
| `just arrived` / `waiting 12m` | How long they have been sitting there |

## Buttons on a tile

Tiles are kept small so more patients fit on the screen. The patient's name is
first, with the token on the right; age, time and doctor run across the tile
beneath it; then one line with the status, the complaint and the fee. Every button shows its whole label; when they do not
fit on one line they run onto the next. **Point at a button** to see what it does.
A long complaint is cut short with *…* — point at it to read the whole line. When the clinic sends on WhatsApp, a small green
WhatsApp mark sits beside **Receipt** and **Rx**; whether it went is written
under the tile's buttons.

| Button | What it does |
|---|---|
| **Arrived** | On an advance booking: the patient has come in. Moves them to Waiting (**F6**) |
| **Consult** | Opens the consultation for this patient (**Enter**) |
| **Complete** | Moves the tile to Completed without a consultation (**F8**) |
| **Fee** | Opens the fee form — see [section 5](#5-taking-the-consultation-fee) (**F4**) |
| **Slip** / **Receipt** | Prints the token slip, or the fee receipt once paid (later copies marked DUPLICATE). The green **WhatsApp** mark beside it sends it to the patient (point at it to see what it sends) |
| **Rx** | Prints the prescription slip. Before the consultation it prints a blank one to write on — the letterhead, the patient and the doctor, the vitals down the left (**Weight, Height, BP, Pulse, SpO₂, Temp** — filled in when already taken, empty when not) and blank space under **Rx**. No ruled lines. It does not wait for the fee. The green **WhatsApp** mark beside it sends it |
| **Reopen** | On a completed tile: moves the patient back to Waiting |
| **Edit Rx** | On a completed tile: opens the consultation to correct the prescription. The tile stays in Completed |
| **Med bill** | On a completed tile, once the pharmacy has billed this token's medicines: prints the pharmacy bill again (marked DUPLICATE). The green **WhatsApp** mark beside it sends it |
| **Cancel** | Cancels the visit — asks **why**, and the reason is required. Greyed out once the fee has been taken or the visit is finished — see below |

## One doctor, one patient at a time

A doctor can have only one patient **In consultation**. Pressing **Consult** on a
second patient of the same doctor is refused with the name and token of the
patient already in the room: *"That doctor is already in consultation with … —
complete that consultation, or send it back to waiting, before starting this
one."* This holds on every computer in the clinic, not only the one you are on.
A doctor going back to their own patient is not a second consultation, and a
tile forgotten yesterday does not block today.

## When a visit can no longer be cancelled

Cancel is for a booking made in error, and it stays available only while
nothing has happened yet. The button goes grey — and the application refuses
the change even if you reach it another way — once either of these is true:

- **The fee has been taken.** There is a numbered receipt in the patient's hand.
  Cancelling would leave that receipt pointing at a visit the register says
  never happened.
- **The visit is completed.** The doctor has finished and the consultation is on
  the record.

A patient who has paid and then leaves is not a cancellation. Mark the visit
**Done**, and handle the money the way you handle any other refund at the desk.
The register keeps showing what actually happened, which is what the day book
and the reports are counting.

A visit that is only part-way through — the patient is in the room, nothing
paid — can still be cancelled.

**Every cancellation needs a reason.** The Cancel dialog has a required
**Reason** box; the token is cancelled only once it is filled in, and the
cancellation is recorded with your name and the time in **Reports →
Cancellations**.

## Choosing tiles or rows

Set in Settings. Tiles are easier to read across a room; rows fit more people on
screen when the clinic is busy. **Everything works the same in either.**

![OPD queue as rows](images/opd-rows.png)

---

# 4. Booking a visit

Click **+ New visit**. The form opens over the screen, in three numbered steps —
who is here on the left, when and why on the right.

![Booking a visit](images/opd-booking.png)

Every control, ringed and explained:

![Booking a visit, explained](images/opd-booking-annotated.png)

## Step 1 — find the patient

| Control | What it does |
|---|---|
| **Search box** | Type a name or a phone number — matches appear as you type |
| **Find** | Searches at once. **Enter** does the same, and opens the new-patient form when nobody matches |
| **Results list** | Everyone matching. **Click the right one** |
| **+ New patient** | Opens the form below to register someone new |

If nobody matches, press **Enter** or **+ New patient**: the new-patient form
opens with what you typed already filled in. Typing alone never opens it.

| New patient field | Notes |
|---|---|
| **Name** | The only one that is required |
| **Phone** | The parent's number. Shared across siblings is normal |
| **Alternate phone** | Optional. A second number for follow-ups and reminders |
| **Age** | In years |
| **Sex** | Male, Female or Other |
| **Back to search** | Returns to the list without adding anyone |

## Step 2 — doctor and time

| Control | Notes |
|---|---|
| **Doctor** | Defaults to whichever tab you were on |
| **Time** | 24-hour, e.g. `09:45`. Defaults to now |
| **Fee** | Defaults to that doctor's usual charge — or **0**, with a note saying why, when the patient is inside the doctor's free-review window or has an unused **health package consultation** |

## Step 3 — complaint

Optional. Whatever you type shows on the queue tile and on the prescription.

> ### A consultation already paid for in a package
>
> Once the patient is picked, the form checks for a health package bought on a
> diagnostic bill whose consultation has not been used yet (see
> [section 11](#11-diagnostics)). It shows *Package consultation (Diabetes
> package) — paid on bill DX00012, use by 03 Jan 2027. No fee.* and sets the fee
> to 0. The tile then reads **Package · no fee**, there is no fee to take, and
> **Slip** prints a slip naming the package bill. Typing a fee back in books an
> ordinary paid visit and leaves the package consultation for later.

Then **Book visit**. A token number is allocated automatically and the form
closes. **Clear** empties the form without closing it; **Cancel** closes it and
books nothing.

The payment method is no longer chosen here — it is asked for when you actually
take the money, in [section 5](#5-taking-the-consultation-fee).

> ### One phone, several children
>
> A parent's number covers the whole family. Typing it lists **every child**
> registered against it, and the message says so: *"3 people are registered on
> this number. Select which one is here."*
>
> The number is matched on its digits, so `9008007001`, `+91 90080 07001` and
> `90080 07001` all find the same family.
>
> If you click **Book visit** without choosing one, the application **stops you**
> rather than quietly registering a fourth child who already exists.

---

# 5. Taking the consultation fee

Click **Fee** on a waiting tile. A small form opens over the screen.

![Taking the fee](images/collect-fee.png)

Every control, ringed and explained:

![Taking the fee, explained](images/collect-fee-annotated.png)

| Control | What it does |
|---|---|
| **Heading** | Token number and the patient's name |
| Line underneath | Age, sex, the booked time and the doctor |
| **Fee (₹)** | What you are actually taking. Filled in from the booking |
| **Paid by** | Cash, UPI or Card. Recorded against the receipt |
| **Print the receipt** | On by default. Turn it off if you do not want paper |
| **Cancel** | Closes it. Nothing is taken and no receipt number is used |
| **Take fee** | Asks once more, then writes the receipt |

## Changing the amount

The fee starts at whatever was quoted when the visit was booked. Change it for a
follow-up seen at half price, a family concession, or a rounding down. A note
appears the moment it differs:

> Booked at ₹300.00. This receipt will say ₹150.00.

That note is there because a concession is a decision and a mistyped digit is
not, and on screen the two look identical.

## The confirmation

**Take fee** does not take the fee. It asks:

> Take ₹300.00 from Baby Anika by Cash?

Only **Yes** writes anything. This is the last gate before a receipt number is
burnt, and it names the three things that get mixed up when two people are at the
desk at once — the amount, the method and the child.

Afterwards the badge on the tile turns green to **Fee paid**, and the message
under the doctor tabs gives the receipt number. Pressing **Fee** again does
nothing; use **Receipt** on the completed tile, or the patient's own record, to
print it a second time.

The receipt's top block reads, across: **Receipt No**, **Date & time**,
**Visit / Token No** (for example `New – A-14`) and **Doctor**; below them
**Patient**, **Age / Sex**, **Phone** and the doctor's **Reg. No**. The phone is
the one on the patient's record, a ten-digit mobile printed as `98480 12345`. If
it is wrong, correct it on the patient's record and print the receipt again. A
patient with no phone shows `—`.

> **Why it asks at all.** A receipt is numbered and dated the moment it is
> written. There is no way to un-write one — a fee taken wrongly has to be
> reversed on paper. Pressing Fee used to take the money immediately, at whatever
> payment method a box at the top of the screen had been left on, and go straight
> to a print preview. Now nothing happens until you have seen the amount, the
> method and the name.

---

# 6. The consultation

Click **Consult** on a tile. Three tabs: **Vitals**, **Prescription**,
**Diagnosis**.

![Consultation](images/consultation.png)

The heading shows the token, the patient, their age and sex, and the doctor.

## The patient's history (Doctor and Admin logins)

Signed in as a **Doctor** or the **Admin**, the consultation also shows the
patient's past. Other logins do not see it — the server refuses them.

| What | Where | What it shows |
|---|---|---|
| **Banner** | Under the heading | **Allergies** and **blood group** from the patient record, and — with Gynecology on — an ongoing pregnancy: weeks, due date and its risk flags |
| **Previous visits** | A panel beside the form, newest first (below it on a narrow screen) | Each earlier visit's date, doctor and diagnosis. Click a visit to open it: complaint, diagnosis, advice, vitals, the prescription, the tests asked for, and the lab results that came back for it — out-of-range values in red. The latest visit opens on its own |
| **Lab tests in progress** | Below the visits | Tests the lab has not finished, and how far each has got — *Sent to lab*, *Sample collected*, *Being checked*. Their readings appear once the lab has **verified** them, not while they are being entered |
| **Other lab reports** | At the end of the panel | Lab results not tied to a visit, such as a walk-in lab order |

Cancelled visits are left out; the last 30 visits are shown.

**Repeat prescription** on an earlier visit copies its medicines into today's
prescription, leaving out any already on it. Check the doses, then save — nothing
is saved until you do.

## Vitals

| Field | Notes |
|---|---|
| **Weight kg**, **BP**, **Temp °F** | |
| **Height cm**, **HR bpm**, **SpO2 %** | |

All six are optional. Record whatever this visit needs.

## Prescription

Pick a medicine and press **Add** — for most lines that is all. Everything else
is filled in for the medicine and the patient, and stays editable. Each medicine
then appears in the list below.

| Control | Notes |
|---|---|
| **Medicine** | Type two letters or more to search our pharmacy. Matches appear underneath — click one to use it |
| **Type** | Tablet, Capsule, Syrup / oral drops (ml), Drops (eye / ear / nose), Tube / cream, Sachet, Injection, Vaccine, Inhaler, Other. Set from the medicine picked (or from a name like *Syp…*, *…cream*); before any medicine, a syrup for a child under 12 and a tablet otherwise |
| **Morning · Noon · Night** | What they offer follows the type: a tablet in `1/4` to `2`; a syrup in ml from `0.3 ml` to `15 ml`; drops and inhaler puffs by count; a tube **Apply**. Filled in for the patient's age — see below |
| **Days** | Length of the course. **3** to begin with, then whatever the last line used; a list offers 1 to 30. An injection starts at 1 |
| **Qty** | **Worked out for you** — tablets for the whole course; a syrup in bottles when the pack says its size (`60 ML`), otherwise 1; one tube, inhaler or bottle of drops. Change it if you want |
| Grey line under the fields | What the course comes to: tablets and strips, or ml over the days and bottles |
| **Dose** | Filled in from the three boxes — `1 tab`, `5 ml`, `Apply`. Type over it if you want something else printed |
| **Instructions** | e.g. "after food" — a list offers the usual ones. Printed under the line |
| **Add** / **Update** | Adds the medicine to the list — or, after **Edit**, puts the changed line back in its place |
| **Clear** / **Cancel edit** | Back to the starting values for this patient |
| **Edit** in the list | Puts that line back in the row above to change it |
| **Remove** in the list | Removes that medicine |

**Starting values by age.** A syrup: 1 ml under 6 months, 2 ml under a year,
2.5 ml under 3, 5 ml under 6, 7.5 ml under 12, 10 ml from 12 — morning and night.
A tablet: ½ morning and night for a child under 12, 1 for anyone older. Drops 2,
inhaler 2 puffs, tube Apply — morning and night. They are a starting point for the
doctor, never a rule: change any box.

**A vaccine** has no times of day and no days — it is given once, here. Its line
prints without Frequency, Days and Qty, and a prescription of vaccines only has
just Medicine and Dose columns. Names like *Pentavalent*, *BCG*, *Typbar TCV* or
*Rotavac* choose **Vaccine** by themselves.

**On the printed prescription** the same amount at every time of day reads as
Dose `5 ml`, Frequency `1-0-1` (which times); different amounts read as Dose
`ml`, Frequency `2.5-0-5` (the amounts).

> ### A finished prescription can still be corrected
>
> On the OPD screen, a completed token has **Edit Rx**. It opens the consultation;
> click **Edit** on the line, change it, **Update**, then **Save**. The token stays
> in Completed.

> ### Prescribing something the clinic does not stock
>
> Type the name and simply **do not pick anything from the list**. The line reads
> *"Not in our pharmacy — it will be written on the prescription only"*, and it is
> added exactly as typed. The parent buys it from an outside chemist.
>
> **It is never added to our medicine records.** A name typed on a prescription
> does not create a medicine, a batch, or a price — our catalogue only ever grows
> when stock is received.
>
> A medicine you **do** pick from the list shows *"In our pharmacy · 60 in stock"*
> and can be pulled straight onto a bill at the counter, with the quantity already
> correct. One prescription can mix the two freely.

## Diagnosis

Every control, ringed and explained:

![The consultation, diagnosis tab, explained](images/consultation-diagnosis-annotated.png)

| Field | Notes |
|---|---|
| **Complaint** | Carried over from booking; edit freely |
| **Diagnosis** | Printed in bold on the prescription |
| **Advice / notes** | Printed under the medicines |
| **Review on** | Follow-up date. Printed as "Review on 01 Aug 2026" |
| **Tests requested** | Only shown once the **Diagnostics** module is switched on — [section 11](#11-diagnostics) |

**Tests requested** works like the prescription: type two letters to search the
test catalogue, click a match or keep typing for one not in it, and click
**Add**. Nothing is billed here — the list is picked up later at the
Diagnostics desk with **Load diagnostic tests**, the same way a prescription
is picked up at the pharmacy counter.

Fee is no longer set here — it is taken from the tile's own **Fee** button,
[section 5](#5-taking-the-consultation-fee).

## Bottom buttons

| Button | What it does |
|---|---|
| **Close** | Leaves the consultation. Asks first if anything is unsaved |
| **Save** | Keeps everything. Patient stays in Waiting |
| **Print prescription** | Saves, then opens the print preview |
| **Save & complete** | Saves and **moves the tile to Completed** |

The **Esc** key does the same as **Close**. While the consultation is open the
rest of the app is greyed out and waits — you cannot wander off to another
screen with a half-written prescription behind you.

---

# 7. Medicines — the catalogue

What each medicine **is**. Set up once per medicine; stock is the next screen.

![Medicines](images/medicines.png)

## The catalogue

The grid has the whole window: medicine, pack, maker, rack, GST %, schedule,
units per pack and stock on hand. Above it sit the search box, **Search**,
**Edit** and **+ New medicine**.

Search matches the **brand name**, the **drug name**, the manufacturer and the
rack. Typing `paracetamol` finds Calpol; typing `calpol` finds it too.

To change a medicine, select the row and click **Edit** — or just **double-click
the row**, which does the same thing.

## The medicine form

Opens over the screen, in three columns: what it is called, what a pack is, and
what it costs and where it lives.

![Adding a medicine](images/medicine-editor.png)

| Field | Notes |
|---|---|
| **Brand name** | What is printed on the pack — *Calpol*. The only required field |
| **Drug / generic name** | The drug itself — *Paracetamol 250mg*. Searched as well |
| **Manufacturer** | Company name |
| **Pack size** | As printed, e.g. `10 TAB`, `60ML` |
| **HSN** | Tax code. `3004` covers most formulations |
| **GST %** | Usually 5 or 12 |
| **Schedule** | `None`, `H`, `H1`, `X`. H1 sales are recorded in a register |
| **Rack** | Where it sits on the shelf. Searchable |
| **Reorder level** | Below this it appears in the Low stock report |
| **Units per pack** | **10 for a ten-tablet strip. 1 for a syrup bottle** |
| **Sell loose units** | Ticked, part of a strip can be sold. Unticked, the counter insists on whole packs |
| **Active** | Uncheck to hide it from the counter |
| **Save medicine** | Saves it and closes the form. The catalogue clears — search box included — for the next medicine |
| **Cancel** | Closes without saving. Nothing already saved is changed |

There is no Clear button, because there is nothing to clear: the form holds one
medicine and Cancel takes it away. The next one gets a fresh form.

> ### Units per pack is what makes loose sale work
>
> Set it to `10` for a strip of ten tablets and stock is counted in **tablets**,
> so a customer can buy five. Leave it at `1` for a syrup bottle — half a bottle
> is not a thing you can sell.

---

# 8. Inventory — what is on the shelf

Everything to do with stock: receiving it, seeing the batches, correcting a
count. Nothing here changes what a medicine *is* — that is the Medicines screen.

![Inventory](images/inventory.png)

Every control, ringed and explained:

![Inventory, explained](images/inventory-annotated.png)

## Finding the medicine

Type any part of the brand name, drug name, maker or rack and click **Search**,
then click the row. The heading at the top of the screen then names the medicine
and how much is on hand, so you always know what you are about to change.

Underneath the grid, **the batches on the shelf** for the selected medicine
appear as small chips — batch number, expiry, MRP and how much is left.

Along the top: **Search**, **Clear**, **Import supplier bill**
(see [section 9](#9-importing-a-supplier-bill)), **Correct count** and
**Receive stock**. The last two need a medicine selected first.

At the foot of the screen, **Recent corrections** lists every count that has been
put right — when, what, was, now, the change, the reason and any note.

## Receive stock

Select the medicine, then click **Receive stock**. A form opens over the screen,
headed with the medicine's name and what is already on the shelf.

**This is the only way stock enters, and it always creates a batch.**

![Receiving stock](images/receive-stock.png)

Every control, ringed and explained:

![Receiving stock, explained](images/receive-stock-annotated.png)

| Field | Notes |
|---|---|
| **Batch no** | Printed on the pack. **Required — it goes on the bill by law** |
| **Expiry** | The pack is good until the **end** of that month |
| **Packs** | How many **packs** arrived — strips, boxes, bottles |
| **Free packs** | Scheme quantity, the "+1" in 10+1. Adds to stock, costs nothing |
| **Rate per pack** | What the hospital paid per pack |
| **MRP per pack** | The price printed on the pack. **The counter prices from this** |
| **Supplier**, **Supplier bill no** | For your records, and what the reconciliation report matches against |
| **Add stock** | Adds it and closes the form, ready for the next line |
| **Cancel** | Closes it. Nothing goes on the shelf |

> ### Packs in, units out
>
> Above the buttons a grey line reads back what you have entered:
> *"20 pack(s) × 15 = 300 tablets onto the shelf"*. You count deliveries in
> strips, the counter sells tablets, and this is the one place the two meet —
> so it says so out loud rather than leaving you to trust it.

Everything goes when the form closes — the supplier and bill number included —
so a price, an expiry or a supplier from the last delivery can never be carried
onto the wrong batch, and a second batch can never be received against a medicine
you had forgotten was still selected.

Double-clicking a row in the grid opens this form too.

> **Adding stock always adds.** Receiving the same batch number again increases
> what is on the shelf. It never replaces it.

## Correct count

For when the shelf and the screen disagree — breakage, a miscount, or something
keyed in wrongly. Select the medicine and click **Correct count**.

![Correcting a count](images/correct-stock.png)

Every control, ringed and explained:

![Correcting a count, explained](images/correct-stock-annotated.png)

| Control | Notes |
|---|---|
| **Batch** | Which batch is wrong. Shows expiry, MRP and current count. Chosen for you when there is only one |
| **True count** | What is **actually** on the shelf, in units. Starts at what the system believes |
| **Reason** | `Recount`, `Breakage`, `Expired`, `Lost`, `Entry error`, `Other` |
| **Notes** | Free text — worth writing for anything unusual |
| **Correct count** | Applies it and closes the form |
| **Cancel** | Closes it. Nothing is corrected |

If the medicine has nothing on the shelf, the form does not open at all — it says
so instead. There is no count to put right, and an empty batch list only invites
a correction against whatever else was selected.

> ### Every correction is recorded
>
> Stock otherwise only moves by receiving or selling, and both leave a document.
> A manual correction has none, so it writes its own — otherwise a shortfall
> looks the same as theft and nobody can say what happened.
>
> The correction and its record are saved together: you cannot get one without
> the other. Setting the count to what it already is is refused, and stock cannot
> go below zero.

---

# 9. Importing a supplier bill

Instead of keying in a delivery line by line, load the file your supplier sends.
**Inventory → Import supplier bill.**

![Import a supplier bill](images/import.png)

## Step 1 — choose the profile and the file

| Control | What it does |
|---|---|
| **Supplier profile** | Which supplier's format this is. Each knows that supplier's date and expiry style |
| **File** | The path. Use Browse |
| **Supplier name** | **Type this** — the file does not contain it |
| **Browse…** | Pick the file. Reads it immediately |
| **Read file** | Re-reads it after changing the profile |

## Step 2 — check what it will do

The summary line reads, for example:
*"Bill SW02236 dated 04 Jul 2026 · 9 line(s) · 9 new medicine(s) · 1042 unit(s) · net ₹15334.00"*

| Column | Meaning |
|---|---|
| **STATUS** | `Matched` — found in your catalogue · `Check` — a likely match, confirm it · `New medicine` — will be created |
| **MEDICINE**, **PACK**, **BATCH**, **EXPIRY** | As the supplier sent them |
| **PER PACK** | **Editable.** Units in one pack |
| **QTY**, **FREE** | Packs billed, and free packs |
| **UNITS** | What will land on the shelf: (qty + free) × per pack |
| **RATE**, **MRP**, **GST** | Cost, printed price, tax rate |

**What the file says** below lists everything worth knowing — the bill date it
read, MRP changes, anything it could not understand.

> ### Check the PER PACK column
>
> The file rarely states how many are in a pack. `30s` is read as 30 gummies.
> `60ML` is one bottle and stays `1` — a syrup is not sixty sellable units.
>
> For strips, **type the real number** before importing. Correct it once and the
> medicine remembers it.

## Step 3 — import

**Import** writes everything in one go. **Close** abandons it — nothing is
written until you click Import.

Afterwards it reports: *"Imported as GRN00003: 9 line(s), 9 new medicine(s), 1042
unit(s) added to stock."*

### What the import guarantees

- **Stock is added**, never replaced. 12 counted by hand plus 5 on the bill is 17
- **The same bill cannot be imported twice.** It is refused by bill number
- **Nothing is written if anything fails.** All of it, or none
- **The supplier's product codes are remembered**, so their next bill matches by itself

---

# 10. The pharmacy counter

Three steps per line: **find the medicine, set the quantity, add.**

Every control, ringed and explained:

![The pharmacy counter, explained](images/counter-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Search** | Any part of the brand, drug, maker or rack. Filters as you type, in any case |
| 2 | **Results** | What is on the shelf: price per unit, how many left, which rack |
| 3 | **How many** | The number. Nine tablets is `9` |
| 4 | **of** | What that number counts — *tablets* or *strips of 10*. Remembered per medicine |
| 5 | **Stock came in — add it** | Puts stock on the shelf without leaving the bill |
| 6 | **Bill items** | Only QTY can be changed. The price comes from the batch |
| 7 | **Net payable** | What the customer pays. GST is already inside the MRP |
| 8 | **Save & print bill** | Saves, deducts the stock, opens the preview |

The printed bill's top block shows **Bill No**, **Date & time** and **D.L. No**,
then **Patient**, **Phone** and **Doctor**. The phone comes from the patient's
record, so a bill for a registered patient, an OPD visit or an admitted patient
carries it. A walk-in billed by name only has no record, so the Phone cell is
blank.

## Add medicine to the bill

| Control | What it does |
|---|---|
| **Medicine** | Type part of the name. A list opens under the box with each medicine's strength, pack, generic name, maker, stock, rack, schedule and **price** |
| **Price** | The price the next unit sells at, per pack and per unit — *₹30.91 / strip of 15 · ₹2.06 per tablet*. **2 prices** marks a medicine whose stock on the shelf is at more than one MRP. Cheapest first; nothing-in-stock last |
| **Choosing** | Click a row, or arrow down and **Enter**. Nothing is chosen for you; the box then shows the full name and the cursor moves to the quantity |
| **Batch** | **The nearest-expiry batch with stock is chosen for you.** When the shelf holds the medicine at more than one price, **Add to bill** first asks which batch — which box is handed over decides what the customer pays. **F10** opens the batch chooser any time |
| **Qty (units)** | **Tablets, not strips.** `5` sells five out of a strip |
| **Add to bill** | Adds the line, then empties the search. The bill is untouched — type the next medicine's name to carry on |
| **Stock came in — add it** | Puts stock on the shelf from here (**F7**). See below |

Two entries of the same medicine — *syp Seezcold* and *syp seez cold* — get
noticed when the second is saved under **Medicines**: it asks whether this is a
different medicine. Medicines entered twice by mistake can be merged — see
[task Q](#q-merge-a-medicine-that-appears-twice).

## The medicine is in the shop but the screen says none

It happens: a delivery arrived and nobody entered it, or it was bought in as a
one-off. **Do not send the patient away and do not leave the bill.**

Click **Stock came in — add it**.

![Adding stock from the counter](images/quick-stock.png)

| Field | Notes |
|---|---|
| **Packs on the shelf** | How many strips, boxes or bottles you are putting in |
| **MRP per pack** | **Required** — nothing can be priced without it. Filled in from the last time this medicine came in |
| **Rate paid** | Leave it if you do not know. It can be filled in when the bill arrives |
| **Batch no** | Enter it if it is on the pack. **Leave it blank and one is allocated for you**, starting `CTR-` |
| **Expiry** | Defaults to two years out. Change it if you know better |
| **Add to shelf** | Puts it in. You come straight back to the bill |

The grey line reads back what you have entered — *"5 pack(s) × 10 = 50 tablets
onto the shelf"* — before anything is committed.

> ### What this costs you, and why it is worth it
>
> Stock added this way has **no supplier bill behind it**, so total purchases
> will not tie out against total sales until that bill turns up. That is a
> deliberate trade: a counter that stops to do paperwork with a patient waiting
> is a counter nobody uses.
>
> Nothing is hidden to buy that. Every entry is a proper goods-inward document
> with the quantity, the MRP, the date and who keyed it, and every one of them
> is listed under **Reports → Stock to reconcile** until it is matched to the
> real bill. You can square the books whenever you like — a week later, a month
> later — because nothing was done quietly.

## Bill items

| Column | Notes |
|---|---|
| **MEDICINE**, **BATCH**, **EXPIRY** | What is being handed over |
| **QTY** | Base units. A line loaded from a prescription shows *6 prescribed · 4 taken* when less than prescribed is sold |
| **PACKS** | Reads back as `2 × 10 TAB + 3` |
| **MRP** | Per pack and per unit |
| **GST %**, **AMOUNT** | Calculated |

**To change a line, click it** (or move to it with ↑ ↓ and press **Enter**). A
small window opens with the quantity and **−** / **+**, **Give full N** to sell
what was prescribed, and the amount as it changes. **Update** saves it,
**Remove** takes the line off, **Close** leaves it as it was. **Delete** on a
selected row removes it straight away, with **Undo** for six seconds. A line
keeps its place when its quantity changes, and a sealed pack cannot be broken.

## Customer (right)

| Control | Notes |
|---|---|
| **Patient** (top, **F9**) | Today's OPD (token, Rx items, *Billed* when done), then anyone on the register by name, phone or patient no., then admitted patients when medicines may go on the IP bill. Enter on no match bills the typed name as a walk-in. **✕** on the chosen patient goes back to a walk-in |
| **Load prescription** (**F6**) | Puts every prescribed medicine that is in stock on the bill. Done for you when you choose a patient still waiting for medicines |
| **Name** | The chosen patient's name. Typed only for a walk-in; defaults to `Guest`. **A walk-in needs no patient record** |
| **Prescribed by** | Filled from the visit. Required on the bill for a Schedule H1 drug |

## Bill saved

Saving any bill — pharmacy, diagnostics, pathology lab, pediatrics — shows a
**Bill saved** window: the bill number, the patient, how it was paid and the
amount. **Print** is ready to press (a second print is marked DUPLICATE),
**WhatsApp** sends it to the patient, **New bill** starts the next one and
**Close** goes back to the screen.

## Totals

```
Gross            what the MRP comes to
Discount         anything taken off
Taxable value    the MRP with GST taken back out of it
CGST + SGST      the tax, split in half
Round off        to the nearest rupee
NET PAYABLE      what the customer hands over
```

| Control | What it does |
|---|---|
| **Payment** | Cash, UPI or Card |
| **Transaction / reference no.** | Only shown for UPI or Card. Never required — for reconciling against the gateway or bank statement |
| **Save & print bill** | Saves and opens the preview |
| **Save without printing** | Saves only |
| **Clear bill** | Empties the counter without saving |

> ### Every bill is settled in full
>
> There is no credit and no part payment — by design, because the clinic does not
> offer them. A bill is paid before it is saved, so nothing is ever outstanding
> and there is no balance to chase.

> ### MRP already includes GST
>
> Tax is never added on top. Ten strips at ₹112 MRP come to **exactly ₹1,120** —
> of which ₹1,000 is the taxable value and ₹120 is GST.

> ### A whole strip always costs what is printed on it
>
> Five tablets from a ₹112 strip of ten cost ₹56. But a **full** strip costs
> ₹112, not ten times the rounded per-tablet price. This matters where the price
> does not divide evenly: ₹87.50 across fifteen tablets is ₹5.83 each, and the
> full strip still costs ₹87.50.

---

# 11. Diagnostics

Optional — off by default. Switched on from **Settings → Features**, and once
on it stays on; the nav button appears immediately, no restart needed. Three
tabs: **Billing**, **Test Master** and **Packages**.

## Billing

Every control, ringed and explained:

![Diagnostics, explained](images/diagnostics-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Patient** | Search by name or phone, same as everywhere else |
| 2 | **Or pull today's OPD test requests** | Today's OPD visits that requested tests and are not yet billed |
| 3 | **Load diagnostic tests** | Picks the patient from that visit and pulls in every test requested for it |
| 4 | **+ Add test** | A searchable popup listing every active test — tick as many as needed. Only enabled once a patient is chosen |
| 5 | **Final amount** | What the patient pays |

With a patient chosen and at least one test on the bill:

![Diagnostics with a loaded bill](images/diagnostics-loaded.png)

| Field | Notes |
|---|---|
| **Status** | `Ordered` until first saved — shown as plain text, since there is nothing yet to move it along. A saved bill gets a real dropdown: `Ordered → Sample Collected → Result Received → Completed` |
| **Discount** | |
| **Referred by** | **Only shown for a patient who did not come through this clinic's own OPD** — one loaded via **Load diagnostic tests** is referred by the clinic itself, so there is nothing to ask |
| **Remarks** | |
| **Payment** | Cash, UPI or Card |
| **Transaction / reference no.** | Only shown for UPI or Card. Never required |
| **Save & print bill** / **Save without printing** / **Clear** | |

A bill **Completed** can no longer be edited — the fields grey out. Move it
along the status list only as far as it has actually got.

> ### When the clinic has its own Pathology Lab
>
> With **Pathology Lab** switched on as well, saving a bill sends its lab tests
> straight to the lab — nothing is typed twice. The *Bill saved* popup says which
> went, e.g. *Sent to the Pathology Lab (LAB00012): Lipid Profile, Liver Function
> Test*. The patient pays **here, once**; the lab collects the sample and enters
> the results.
>
> A test goes to the lab when it is linked to a lab report in the **Test Master**
> (below), or when the lab has a report of exactly the same name. Anything else —
> an X-ray, an ECG, a test sent outside — stays with Diagnostics.
>
> Open the bill again and a line under **Tests** shows how far the lab has got,
> and the bill's status follows: *Sample collected* when the lab takes the
> sample, *Result received* when it verifies the results. Change the tests and
> the lab's order follows — but once the lab has collected a sample or entered a
> result, that test cannot come off the bill until the lab marks it **not
> reported**. Deleting the bill is refused for the same reason.

> ### Two ways in, same result
>
> **+ Add test** is for a walk-in with no OPD visit today — search the patient,
> then search and tick tests one at a time. **Load diagnostic tests** is for
> a patient the doctor has already seen — it does the patient and every
> requested test together in one click, the diagnostics equivalent of
> **Load prescription** at the pharmacy counter. Either can add more tests
> to the same bill afterwards.

### Selling a health package

Beside **+ Add tests** is a dropdown of the active packages. Choosing one puts
the package on the bill: its price once, then its tests and the consultation
listed underneath as *included*. Other tests can still be added at their own
price; a test the package already includes is not charged twice.

| What | How it works |
|---|---|
| **Total** | The package price plus any other tests, less the discount |
| **The printed bill** | A *Package: …* line with the price, each included test, and *Doctor consultation (use by …)* |
| **Opening the bill later** | Shows whether the consultation is **Not used yet** or **Used on V00045** |
| **The consultation** | Used by booking the patient into OPD — see [section 4](#4-booking-a-visit). Once only; cancelling that visit gives it back |
| **What is kept** | The price, tests, doctor and use-by date as sold. Changing the package later does not change a bill already raised |
| **Deleting the bill** | Refused once its consultation has been used |

The whole package amount is counted as diagnostics revenue.

## Test Master

The list **+ Add test** and **Load diagnostic tests** both draw from.

![Test Master](images/diagnostics-test-master.png)

| Control | What it does |
|---|---|
| **Search** | By name or category |
| **+ New test** | Opens a popup: name, category, price |
| **Edit** | Opens the highlighted test. Double-clicking the row does the same |
| **Active** | Tick to show it in billing. Deactivate a test rather than delete it once it has been billed — past bills keep their own price regardless |
| **Pathology Lab report** | Only with the Pathology Lab switched on. The lab report this test is run as — e.g. *LFT* as *Liver Function Test (LFT)*. Left at the first choice, it goes to the lab report of the same name if there is one (*Same name: …*), otherwise it is **not a lab test** and stays with Diagnostics. The line under it says which |

A set of common tests is preloaded on first run — complete blood picture,
blood sugar variants, liver and kidney function, thyroid, dengue and malaria
screens, urine and stool routine, vitamins, and more — editable from here.
Nothing is ever re-inserted or overwritten on a later update.

A test that is part of a package cannot be deleted until it is taken out of
the package; deactivate it instead.

## Packages

A health package is a set of tests, and optionally one doctor consultation, for
one price — for example *Diabetes package: fasting sugar, HbA1c and a
consultation for ₹1999*.

| Control | What it does |
|---|---|
| **+ New package** / **Edit** | Opens the package form |
| **Package name** | Required, and unique |
| **Package price** | What the patient pays. The form shows what the tests would cost on their own |
| **Tests** | Search and click to add; **Remove** to take one out |
| **Includes one doctor consultation** | Tick for a package with a consultation |
| **Consultation with** | **Any doctor**, or one particular doctor |
| **Use within (days)** | How long after the bill the consultation can be used. **0** for no limit |
| **Active** | Only active packages can be sold. **Deactivate** a package once sold rather than delete it — a sold package cannot be deleted |

---

# 12. Patients

![Patients](images/patients.png)

Search by **name, patient number or phone** — the list narrows as you type; no
need to press Enter. A phone number lists the whole family.

## The register

Patient no, name, phone, age, sex and allergies, across the whole window. Click a
row to select it — the history underneath fills in with that patient's visits and
bills.

Along the top: **Search**, **Clear**, **Edit**, **New vaccination** and
**New diagnostic bill** (each shown only once its own module is on —
jumping straight to Pediatrics or Diagnostics with this patient already
chosen), and **+ New patient**.

## The patient form

**+ New patient** registers someone without booking a visit. **Edit** opens the
selected patient — as does **double-clicking the row**.

| Field | Notes |
|---|---|
| **Patient no** | Top right. Allocated on save, e.g. `P00012` |
| **Name** | Required |
| **Phone** | The parent's number. Shared across siblings is normal |
| **Alternate phone** | Optional. A second number to try for follow-ups and reminders — shown as *Alt* in the register and on the Reminders screen. Searching still uses the main phone |
| **Date of birth** | Optional — set it and **Age fills in and locks itself**, worked out from it |
| **Age** | Required **unless a date of birth is set**. Typed directly otherwise |
| **Sex** | |
| **Blood group** | Optional |
| **Parent / guardian** | Optional, and only shown once the age is under 18 |
| **Address**, **Allergies** | Optional. Allergies show against every prescription |
| **Save patient** | Saves and closes. The register clears — search box included — for the next patient |
| **Cancel** | Closes without saving. Nothing already saved is changed |
| **Remove** | Only for somebody already registered, and it asks first. Refused if they have visits on record |

**Name, and either an age or a date of birth, are required.** Nothing else is.

Correcting a name or phone number here also corrects it on the patient's
appointments, the slip and the reminders list — so a reminder goes to the
number on file now, not the one given when the appointment was booked. Bills
already printed keep the details they were printed with.

> **The register clearing after Save is deliberate.** This screen used to keep the
> patient loaded in a column on the right, and typing the next child's name over
> it and pressing Save changed the child you had just registered instead of adding
> the new one — the first child left the register without a trace. Each patient
> now gets a form of its own. To carry on editing the same patient, search for
> them again and click Edit.

## History

**Visits & prescriptions** — every visit ever, with diagnosis, fee and receipt
number. Select one, then:

- **Print prescription** — prints it however long ago it was
- **Print fee receipt** — prints the receipt again, marked DUPLICATE

**Medicine bills** — every bill for this patient, with **Print bill**.

**Diagnostics history** — every diagnostic bill for this patient, with its
status and **Print bill**. Only shown once that module is on.

**Vaccination history** and **Growth chart** — every dose given and every
measurement recorded for this child on [Pediatrics](#20-pediatrics), most
recent included. Both shown only once that module is on.

**Lab results** — this patient's pathology tests, newest first, with their
status. Once the lab has verified a test, **Results** opens its readings
(out-of-range values in red) and **Print** gives the lab's report — for an order of
several tests, ticking which ones first (see [Printing some of the tests](#printing-some-of-the-tests)). Shown to
**Doctor** and **Admin** logins, once Pathology Lab is on. The same list is on
[Pediatrics](#20-pediatrics), on [Gynecology](#23-gynecology) (**Show lab
results**), on an in-patient's file (the **Lab results** tab) and on the
[Dentist screen](#18-the-dentist-screen).

![Vaccination history, on a patient's own record](images/patients-vaccination-history.png)

> This is where you go when someone returns weeks later having lost a receipt.

---

# 13. Reports

![Reports](images/reports.png)

## Finding a report

Every report the clinic has sits under **Reports** in the menu on the left.
Click the **+** beside it and the groups open — Money, Clinic, Pharmacy,
Diagnostics, Dentist, In-patients — and each group has a **+** of its own, with
the number of reports in it beside the name, so you can see what is in a group
without opening it.

Above the groups, **“5 of 24 shown”** tells you how much is open, and **Expand
all** opens every group at once (then offers **Collapse all**). A group that is
shut but holds the report you are reading keeps a small blue dot, so you never
lose your place.

With everything open the menu is taller than the screen, so it scrolls — the
scrollbar is on the right-hand edge of the menu — and it moves itself to show
the report you are reading, so opening a report from elsewhere never leaves you
hunting for it.

Whatever you leave open is remembered for you, on your own machine: the
pharmacist and the dentist can keep different menus on the same system. A small
clinic — four groups or fewer — starts with everything open, because there is
nothing to be gained by folding away fourteen reports. A clinic running every
module starts with just the group you are reading from.

A module you have switched off in **Settings → Features** takes its whole
group with it — the heading and its reports together. A clinic with no dentist
never sees the dental reports.

If you work with the menu collapsed to icons, use **Choose report** at the top
of the screen instead. It lists the same reports with a line about each one,
and you can type to narrow them — searching *stock* finds both stock reports,
searching *inspector* finds the Schedule H1 register.

The heading on the screen is the report's own name, with its group above it, so
a printout or a screenshot says what it is.

## What each report is for

Figures above the table belong to the report under them. The pharmacy and
consultation totals sit over the **Day book** and the **GST summary**; the
Collections report has its own cards for cash, UPI and card.

| Report | What it is for |
|---|---|
| **Day book** | Every bill for the day. **Find any bill** searches every date by bill number or customer name. **Reprint selected bill** prints it again |
| **GST summary** | Taxable value, CGST and SGST grouped by rate — what a return needs |
| **OPD register** | Every visit, diagnosis, fee, and whether it was paid |
| **Expiring soon** | Batches within 90 days of expiry. Return these to the distributor |
| **Part packs** | Opened strips with less than a full pack left — sell these first, or write them off deliberately under Inventory → Correct the stock count |
| **Stock to reconcile** | Everything put on the shelf at the counter with no supplier bill behind it. See below |
| **Low stock** | Anything at or below its reorder level |
| **Stock register** | Every batch on hand, searchable, with running totals for products, batches, units, cost value and MRP value |
| **Schedule H1 register** | Statutory record of H1 sales, by date range, with a running total. **Keep for three years** |
| **OPD by doctor** | How many patients each doctor saw and what their consultations brought in, over the dates chosen |
| **Collections** | All the money taken, from every screen. The cards at the top — **Total**, **Cash**, **UPI**, **Card** (and **Insurance** when there is any) — filter the table when clicked |
| **Concessions** | Every concession given on any bill, with its reason and who gave it |
| **Cancellations** | The cancellation audit log: every appointment, OPD token, admission, IP bill, dental case, dental procedure, dental lab test, dental lab work and skipped vaccine reminder in the dates chosen — when, which screen, what, the patient, the amount taken off, **the reason** and **who** did it. Totals show the count, the amount and how many each person cancelled |
| **Diagnostics** | Today's diagnostic bills, with **Reprint selected bill**. Only shown once that module is on |
| **IP census**, **Admissions & discharges**, **IP bills**, **IP dues**, **Bed occupancy** | In-patients — shown once that module is on |
| **Dental dues**, **Sittings due**, **Dental takings**, **Lab work pending**, **Lab tests by doctor** | Dentist — shown once that module is on. *Lab tests by doctor* lists the pathology tests each dentist ordered, with a total per doctor |

Every report has **From** and **To** dates where a range makes sense, and
exports to **Excel** (**F7**) or **PDF** (**F8**). A range can be at most a year
(366 days, so a whole financial year fits); for a longer period, run it a year at a time.

## Stock to reconcile

When the counter adds stock to serve a patient, there is no supplier bill behind
it yet. Until there is, purchases will not tie out against sales — so every one
of those entries is listed here with the date, medicine, batch, quantity on
hand, MRP and the rate paid.

Work through it whenever it suits you. For each row, find the supplier bill it
belongs to and check the quantity and the rate against it. A batch number
starting **`CTR-`** was allocated by the system rather than read off the pack, so
those are the ones worth checking against the real batch number.

The list is not a warning and does not have to be empty. It is a worklist.

---

# 14. Printing

Everything previews before any paper moves.

![Print preview](images/print-preview.png)

**Print** sends it. **Close** goes back. If no printer is set up the application
says so plainly instead of failing, and you can still preview.

The preview opens with the whole sheet fitted to the window, so you can see the
page the way it will come out of the printer before deciding.

| Control | What it does |
|---|---|
| **+** / **−** | Zooms in and out. Also **Ctrl** with the mouse wheel, or **Ctrl +** and **Ctrl −** |
| **Fit** | Back to the whole page in view. Also **Ctrl 0** |
| **‹** / **›** | Moves between pages on a document that runs to more than one. Greyed out when there is only one page |

Zoomed in past the window, the sheet scrolls — useful for checking a batch
number or a total without printing a test copy. Resizing the window re-fits the
page until you zoom yourself, after which it leaves your zoom alone.

| Document | Number | Print it from |
|---|---|---|
| Tax invoice (medicines) | `INV00001` | Counter · Reports day book · patient record |
| Consultation receipt | `RCP00001` | OPD tile · patient record |
| Prescription | `V00001` | Consultation · OPD tile · patient record |

**Anything can be reprinted at any time.** A reprint is stamped **DUPLICATE** so
it cannot be mistaken for the original.

---

# 15. Worked examples

Real situations, start to finish, with the numbers.

---

## Example 1 — Nine tablets out of a strip of ten

**A mother wants only nine Paracetamol.** A strip holds ten and costs ₹30.

| Step | What you do |
|---|---|
| 1 | **Pharmacy counter** → type `parac` |
| 2 | Click **Paracetamol 500mg**. It says *"590 tablets in stock · ₹3.00 each"* |
| 3 | **How many** `9`, **of** `tablets` |
| 4 | **Add to bill** |

**What you get**

- Bill line: `0 × 10 TAB + 9 tablets`, amount **₹27.00**
- Shelf: 590 → 581 tablets
- The opened strip has one tablet left in it, and the next customer gets that first
- The search box empties, ready for the next medicine. The bill keeps the line

> **Why not ₹270?** Because the medicine says ten tablets per pack, so a tablet
> costs ₹3.00, not ₹30.00. If it charged ₹270, that medicine has **Units in one
> pack** set to 1 — see task P.

---

## Example 2 — Two whole strips

Same medicine, but the customer wants two full strips.

**How many** `2`, **of** `strips of 10` → 20 tablets, **₹60.00**.

A full strip always costs exactly the MRP printed on it. Two strips is exactly
twice that — never ₹59.90 or ₹60.10.

---

## Example 3 — The medicine is found but has no stock

**A prescription asks for Cetirizine syrup. The counter shows it, greyed, with
"out of stock" — but you can see the bottles on the shelf.**

This is the commonest situation in a new system: the delivery arrived and nobody
entered it.

| Step | What you do |
|---|---|
| 1 | Click the medicine anyway. The summary reads *"Cetirizine 10mg · out of stock"* |
| 2 | Click **Stock came in — add it** |
| 3 | **Packs on the shelf** `5`, **MRP per pack** `85.00` |
| 4 | Leave batch and expiry blank if you do not have them |
| 5 | **Add to shelf** |

**What you get**

- Five bottles on the shelf, sellable immediately
- A batch numbered `CTR-260727-1432` — allocated, not printed on the pack
- A line in **Reports → Stock to reconcile** until the supplier bill arrives

You are back on the same bill. Nothing was lost.

---

## Example 4 — The doctor prescribes something you do not stock

**Dolo syrup, which the shop has never carried.**

The doctor types the name and **does not** pick anything from the list. The hint
reads *"Not in our pharmacy — it will be written on the prescription only"*.

It is printed on the prescription and **never added to your medicine records**.
At the counter, **Load prescription** names it: *"Not added: Dolo Syrup"*. Tell
the parent to buy it outside.

---

## Example 5 — A course that spans two batches

**Twenty tablets. The oldest batch holds seventeen.**

You type `20`. The counter splits it and tells you:

> *Paracetamol: 20 from 2 batches — 15 from PC1234, 5 from PC1180.*

Two bill lines, because the batch number of what you actually hand over must be
printed. The split falls at **fifteen, not seventeen**, so one whole strip is
charged at the printed price and only five are loose — ₹116.65, the same as if
one batch had covered it.

On the printed bill both lines sit under one **Paracetamol** heading, so it does
not read as two separate items.

---

## Example 6 — Nine tablets, but only six left

You type `9`. Nothing is added, and it says:

> *Only 6 tablets of Paracetamol 500mg left to sell.*

Sell the six, or add stock. It never quietly sells you fewer than you asked for.

---

## Example 7 — A sealed pack that cannot be split

**ORS sachets, sold as a box of ten, "Sell loose units" unticked.**

You type `7` and it refuses:

> *ORS Powder is not sold loose — it goes out in whole packs of 10. Enter 10 for
> 1 pack.*

Untick that box on any medicine that must leave the shop whole.

---

## Example 8 — A whole visit

**Aarav, four years old, fever.**

| Step | Screen | What happens |
|---|---|---|
| 1 | OPD → **+ New visit** | Booked, token 4 |
| 2 | Tile → **Fee** | ₹300 taken, receipt printed |
| 3 | Tile → **Consult** | Fever, viral fever, three medicines prescribed |
| 4 | Counter → **Patient**: token 4 | Paracetamol added; Cetirizine reported *no stock*; Dolo reported *not added* |
| 5 | **Stock came in — add it** | Five bottles of Cetirizine on the shelf |
| 6 | **Load prescription** again | Both now on the bill |
| 7 | **Save & print bill** | 9 tablets + 1 bottle = **₹112.00** |

The parent buys the Dolo syrup outside. Everything else is on one bill, with
batch numbers and expiry printed on it.

---

# 16. What the system will and will not do

Worth reading once. It is the difference between trusting a number and checking it.

## Situations it handles for you

| Situation | What happens |
|---|---|
| **A child needs 9 tablets from a strip of 10** | Priced per tablet, nine come off the shelf, and the bill shows `0 × 10 TAB + 9` |
| **A course needs 20 but the oldest batch holds 15** | Split across two batches, two lines, both batch numbers on the bill. Nearest expiry goes first |
| **A course needs 20 and there are only 12** | It bills 12 and says *"Short: Amoxicillin (12 of 20)"*. It never quietly bills less without telling you |
| **A strip of 15 and a strip of 10 of the same drug** | Each batch prices against the pack it actually came in. Old stock is never repriced |
| **A medicine is prescribed that you do not stock** | Written on the prescription, named at the counter, never added to your records |
| **A medicine has run out mid-queue** | Add it from the counter — see [section 10](#the-medicine-is-in-the-shop-but-the-screen-says-none) |
| **A doctor requests a lab test during consultation** | **Load diagnostic tests** at the Diagnostics desk pulls it in with the patient already chosen — see [section 11](#11-diagnostics) |
| **A patient's age is not known exactly** | Enter a date of birth instead and age is worked out and kept current, not typed once and left to go stale |
| **Stock is expired** | Never dispensed. It stays on the shelf listing so you can see it and return it |
| **A sealed pack that cannot be split** | Untick **Sell loose units** and the counter insists on whole packs, telling you the number to type |
| **A Schedule H1 medicine** | Cannot be saved without the prescribing doctor. It goes in the register automatically |
| **Two people on one phone number** | Both appear when you search. You pick which child is here |
| **Two patients registered one after the other** | The screen clears after each save, so the second is a new record. It cannot overwrite the first |
| **A batch expiring within a month** | Still sold first, and the counter says so before the customer leaves — batch, month and days remaining |
| **The same supplier bill loaded twice** | Refused. The invoice number is what stops it |
| **The same batch delivered again** | **Added** to what is there. Never replaced |
| **The count on the shelf is wrong** | Correct it with a reason. Every correction is recorded with was, now and why |
| **A printer is not attached** | Everything previews on screen first. Nothing is lost by not printing |
| **The power goes off mid-bill** | Nothing is half-saved. A bill either exists completely or not at all |
| **Something unexpected fails** | It says so in plain words and keeps running. Your saved data is safe |

## Situations it does not handle — check these yourself

| Situation | What you need to know |
|---|---|
| **A customer returns medicine** | **There are no returns in this version.** Do it on paper and correct the stock count with reason *Other* and a note |
| **Part payment, or paying later** | Not supported, on purpose. A bill is paid in full when it is saved |
| **Purchases balanced against sales** | Will **not** tie out while anything sits in **Reports → Stock to reconcile**. That list is the gap, and it is deliberate |
| **The rate paid on counter-added stock** | Defaults to zero, so anything added that way looks like pure margin until you fill the real rate in |
| **No discounts** | The counter charges MRP. There is no discount box, by choice |
| **A batch more than a month from expiry** | Sold first, correctly, but not flagged. Watch **Expiring soon** for what to return |
| **Two people billing at once** | One PC, one till. This is not built for two counters on the same data |
| **Changing units per pack after stock exists** | Offered as a re-count, and you should accept it. Declining leaves the shelf being sold by the pack |
| **A medicine deleted or made inactive with stock on it** | It disappears from the counter but the stock is still counted in reports |
| **Anyone can do anything** | There are no logins or permissions. Everyone using the PC has the same rights |

> ### The one number to sanity-check daily
>
> **Reports → the totals along the top.** The day's takings in the drawer should
> match pharmacy sales plus fees collected. A bill line can no longer be
> repriced, so a difference means cash was taken out or a bill was not saved —
> both worth finding on the day rather than at month end.

---

# 17. When something goes wrong

## The application does not close on an error

If something unexpected happens it tells you in plain words, writes the details
to the log, and **keeps running**. A half-typed bill is not lost. You will see a
message like:

> *Taking the fee could not be completed. The change could not be saved — it may
> already exist, or a required field is missing. Nothing was changed.*

## The screen is blank, or says "Failed to load module script"

This happens just after a new version of HMS is put on the server, in a tab that
was opened before it. The app reloads itself once when it notices; if the screen
is still blank, press **Ctrl+F5** (or close the tab and open HMS again). If even
that leaves it blank, the new version was not put on the server completely — ask
whoever installed it to upload the frontend package again.

## Things it refuses on purpose

| It says | Why |
|---|---|
| "Only 3 × 10 TAB + 4 left of …" | You cannot sell stock you do not have |
| "Batch … expired on …" | Expired medicine cannot be dispensed |
| "3 people match that. Select which one" | Siblings share a phone; the wrong child is worse than a second click |
| "This patient has visits on record" | Deleting them would orphan their bills |
| "Bill … was already received on …" | Importing twice would double your stock |
| "No MRP" during import | The counter prices from MRP and cannot sell without one |
| "Batch number is required" | It has to appear on the bill by law |
| "Say why …" | Every cancellation needs a reason — it is kept in the audit log |
| "That doctor is already in consultation with …" | One patient at a time per doctor — complete that one, or send it back to waiting |
| Lab tests "cannot be cancelled" | The lab has already taken the sample |

## Your data

Everything is in one file: `C:\ProgramData\TwinkleHMS\twinkle.db`. Copy that file
and you have copied the clinic.

**Backups** are automatic — one per day into `C:\ProgramData\TwinkleHMS\backups`,
keeping the last 14. That protects against mistakes, **not against the PC dying**.
Copy the folder to a pen drive weekly.

**The log** is at `C:\HMS\Logs`, one file per day, 30 days kept. Settings has an
**Open log folder** button and shows the exact path. Send that day's file when
reporting a problem.

## Changing where things are kept

`appsettings.json` sits next to the application and can be edited in Notepad.
Restart the application afterwards.

```json
{
  "LogDirectory": "C:\\HMS\\Logs",
  "DatabasePath": null,
  "BackupsToKeep": 14,
  "LogDaysToKeep": 30
}
```

| Setting | Notes |
|---|---|
| `LogDirectory` | Where daily logs are written |
| `DatabasePath` | Full path to the database file. `null` uses `C:\ProgramData\TwinkleHMS\twinkle.db` |
| `BackupsToKeep` | Daily database backups kept before the oldest is deleted |
| `LogDaysToKeep` | Days of logs kept |

Use double backslashes in paths, as above.

> If the folder cannot be written to — a locked-down PC, or a network drive that
> is offline — the application does **not** fail. It falls back to
> `C:\ProgramData\TwinkleHMS\logs`, and the first line of the log says which
> folder it wanted and which it used. The same applies to a settings file with a
> typo in it: built-in defaults are used and the log says so.

## Not in this version

Sales returns and credit notes · purchase returns · inter-state IGST ·
e-invoicing · multi-terminal use · the Schedule X narcotic register.

**Credit and part payment are not missing — they are deliberately absent.** The
clinic settles every bill in full at the counter, so there is no outstanding
balance anywhere in the system and nothing to reconcile.

The GST arithmetic and the invoice layout are correct for a retail counter, but
this is not a certified e-invoicing integration. Have a CA review the GST summary
before it feeds a return, and confirm register formats with your local drug
inspector.

---

# 18. The Dentist screen

Optional — off by default, same as Diagnostics. Switched on from **Settings
→ Features**; the menu item appears immediately, no restart needed.

Search the patient at the top (name, phone or patient no.; **Enter** picks the
first match). Under the patient's name sits the **medical alert** strip, and
under that the tabs:

**Cases · Chart · Plans · Treatment · Payments · X-rays · Lab tests · Dental lab work**

*Lab tests* is there only while **Pathology Lab** is switched on.

## Medical alerts

A red strip whenever the patient has something the dentist must know before
touching them — diabetes, high BP, heart disease, blood thinners, a bleeding
disorder, asthma, epilepsy, pregnancy, thyroid, kidney disease, hepatitis, HIV —
and any allergies (kept on the patient's own record under **Patients**).
**Edit** ticks the conditions and notes other medicines.

With the lab on, the strip also shows:

- **Recent lab:** the patient's out-of-range results from the last 90 days,
  the ones that matter most first — INR, blood sugar, haemoglobin, platelets,
  clotting times.
- **Reminders** when a check is missing: a diabetic with no sugar test in the
  last 30 days; a patient on blood thinners or with a bleeding disorder with no
  INR or clotting test in the last 7 days. **Order tests** opens the order
  straight away.

## Cases

The patient's cases — what, which teeth, started, status, total, paid and
balance. **Click a case** to see it below, with its procedures and the buttons
**Sittings**, **Payments**, **Print case sheet**, **Complete case**, **Cancel
case** and **Close**.

**Open a new case**

1. **Doctor** — who is treating.
2. **Against** — **Procedures** or a **Package**.
3. One row per procedure: the **procedure** (its price fills the amount), the
   **teeth** (type *36, 37* or click **Chart…** to pick them on the tooth
   drawing) and the **amount**, which can be changed. **Others (type what was
   done)…** takes any work not in the list with your own amount.
4. **+ Add another procedure** for each further one. Several procedures done as
   one treatment — a root canal and a crown on the same tooth — belong on one case.
5. **Notes** if needed, then **Open case** (**F2**).

While a case is open its procedures can be **edited**, more can be added, and
one can be **removed** — removing asks why (see *Cancelling* below).

## Chart

The tooth chart (FDI numbering, upper and lower, right and left), each tooth
drawn by its type. **Click a tooth** to record what is wrong with it — decayed,
missing, filled, root canal treated, crowned, implant, fractured, to be
extracted, or watch — with a note; the condition is drawn on the tooth. **Set
healthy** clears it. **Show milk teeth** switches to the child's chart. Below
the chart, every recorded tooth with its condition, note and date.

## Plans

A treatment plan is an estimate for the patient to agree to before anything is
started. **New plan**: a title, the doctor, the procedures with teeth and
prices, and notes for the patient. **Print estimate** gives the patient a copy.

A plan is **Proposed** until you **Mark accepted** or **Mark declined** (**Back
to proposed** undoes it). From an accepted plan, tick the lines to start — or
**Tick all** — and **Start as one case** or **Start as separate cases**. The
plan list shows how many of its lines have been started.

## Treatment

For the case chosen on **Cases** — its name, status, total, paid and balance
stay at the top, with **Print case sheet** and **Switch case**.

- **Add a sitting** (**F7**): the work done, any anesthesia (its cost fills in),
  and **Next sitting on** — a date and time, which is booked as a Dentist
  appointment so the patient appears in **Appointments** and the reminders.
- **Replacements**: crowns, bridges, dentures and other items charged on the
  case. X-ray charges and lab test charges appear here too, as their own lines.

## Payments

Record a payment on the case — **Amount** (need not be the whole balance),
**Mode** (Cash, UPI, Card), then **Record payment** or **Record & print**. A
**Concession** with its reason can be given within the limit set in Settings.
Every payment on the case is listed below with its receipt number. A cancelled
case takes no payments; reopen it first.

## X-rays

**Add X-ray**: the type (IOPA, OPG…), teeth, date taken, the picture — from the
sensor, or a phone photo of the film; JPG, PNG or PDF up to 8 MB, can be added
later — the findings, and a **charge** (0 for none; a charge goes onto the case
as its own line). **View** opens the picture with **Zoom in** / **Zoom out**.

## Lab tests

Pathology tests ordered for this patient — see [task V](#v-order-lab-tests-from-the-dentist-screen).
**Order tests**: the case to bill on, **Requested by**, then the tests as rows
(**Add a test**, or **Or a panel** for a package from Masters at the package
price), a note for the lab, and **Send to lab**. The charge goes on the case.

The list shows each order's status — *Sent to lab*, *Sample collected*,
*Being checked*, *Ready* — and the tab shows **N new** when
results have come in. **Results are shown once the lab has verified them**,
out-of-range values in red; **Print** gives the lab report. An order can be
**cancelled** (with a reason) only until the lab has taken the sample; its
charge then comes off the case.

## Dental lab work

Crowns, bridges, dentures and other work made by an outside dental lab.
**Send to lab**: the work, the lab, teeth, shade, material, the case it is for,
sent on, due back, the **lab cost** (what the lab charges the clinic — not added
to the patient's bill) and notes. Mark it **Received**, then **Fitted**, or
**Back to lab** for a remake. Overdue work is marked. **Cancel** asks why.
**Reports → Lab work pending** lists everything still out.

## Cancelling a case or taking a procedure off

**Cancel case** and **Remove** on a procedure always ask **why** — the reason is
required and goes into **Reports → Cancellations** with your name and the time.
A cancelled case shows its reason and date, and can be reopened (**Reopen
case**).

If lab tests are ordered on the case, the dialog lists them first:

- Tests the lab **has not sampled yet** are cancelled **with the case**, and
  their charge comes off it. When taking off one procedure you choose whether
  to cancel them too.
- Tests the lab **has already started** cannot be cancelled; their charge stays
  on the case. As a cancelled case takes no payments, collect for those tests
  first — or complete the case instead of cancelling it.

## The case sheet

**Print case sheet** prints the whole case — the patient, doctor and status,
the procedures and teeth, case notes, every sitting, the replacements, what has
been paid and the balance, and the lab tests with their results once verified.

The masters this screen bills against — **Procedures**, **Dental
Replacements**, **Anesthesia Types** and **Dental Packages** — live under
**Masters**, alongside Pediatrics' Vaccine Master and the Procedure Master both
specialties draw from.

---

# 19. Appointments

Optional — off by default, same as Diagnostics. Switched on from **Settings
→ Features**; the nav button appears immediately, no restart needed. Two
tabs — **Today's appointments** and **Book appointment**. Reminders have their
own item in the menu — see **Reminders** below.

## Book appointment

Pick a patient above the form the same way as everywhere else — search by
name or phone, or **+ New patient** for someone not yet registered.

![Appointments — Book appointment, explained](images/appointments-book-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Date** | yyyy-MM-dd. Defaults to tomorrow |
| 2 | **Doctor** | Every appointment is booked against one doctor |
| 3 | **Module** | Which module the visit is for — General (OPD), Pediatrics, Dentist or Pathology Lab. Only modules actually switched on are offered |
| 4 | **Book & print** | Books it and opens a printable slip. **Book without printing** skips the preview |

When the clinic has **Welcome on WhatsApp when an appointment is booked** on
(**Settings → Features**), the welcome goes out as soon as the appointment is
booked, and the message under the form ends with *WhatsApp welcome sent.* — or
says why it was not (no phone number on file, for example). The appointment is
booked either way. The wording is fixed, never typed:

> Hello Ravi Kumar, Welcome to Sunrise Clinic. Your appointment with Dr. Priya
> Nair is booked for Sat, 5 Dec 2026 at 10:30 AM. Thank you, Sivayaan
> Technologies.

## Today's appointments

![Appointments — Today's appointments, explained](images/appointments-today-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Day** | Any day, not just today — pick one to see its own list |
| 2 | **The list** | Everyone booked for the chosen day, across every module |
| 3 | **Check in** | Converts the appointment into a real OPD visit and hands it a token. A Dentist patient with an open dental case checks in as a **dental sitting** — no consultation fee. A review within the valid days, or a package consultation, is checked in with no fee due too; the message says which |
| 4 | **Cancel** | A reason is required — kept against the appointment, not just a silent removal |
| 5 | **Reschedule** | Moves it to a new date and time without cancelling and rebooking |
| — | **WhatsApp welcome** | Sends the welcome for that appointment with one click. Shown while WhatsApp is on for the clinic and the appointment is still scheduled. Once sent, the row says *Welcome sent on WhatsApp* and the button reads **Resend welcome** |

The patient's name and phone on the list are the ones on file now — editing the
patient corrects them here too.

## Reminders

**Reminders** is its own item in the menu (the bell), there whenever OPD,
Pediatrics or Appointments is on.

At the top: **Reminded today**, **This week** (from Monday), a bar for each of
the **Last 7 days**, and the **Last reminder sent** — when, to whom, for what,
and whether on WhatsApp or marked by hand. A patient counts once a day, however
many things one message covered.

| | Control | What it is for |
|---|---|---|
| 1 | **Due within (days)** | How many days out counts as due — editable, not limited to the presets |
| 2 | **Show** | **All**, **Follow-ups** (the follow-up date the doctor set on the prescription), **Vaccinations** (doses due by the child's age and the vaccination schedule, with Pediatrics on) or **Appointments** |
| 3 | **The list** | One row per patient, with the patient's age today (*6 weeks*, *1Y 6M*) under the name. A child due three vaccines and an appointment is one row naming them all, with each due day on its own line |
| 4 | **Last visit** | The last visit the patient came to, or *Not seen yet*. Click **Due** or **Last visit** to sort by it; click again to reverse |
| 5 | **Last reminded** | When the patient was last reminded of anything, and how |

**Follow-ups** come only from the follow-up date the doctor sets on the
prescription — a visit without one makes no reminder. A follow-up leaves the
list once the patient has come back. **Vaccinations** fall due from the child's
date of birth and the Vaccine Master, and leave the list once given.

A vaccination is only chased **from the day the patient registered with you**.
A three-year-old registering today has a dozen doses behind them that this
clinic never saw; listing those would bury the ones actually coming up and read
as if a year of care had been neglected. Doses that fell due after they joined
are still chased, including ones recently missed (up to six weeks past due).

Rows are coloured by what they are: a dose **already past its date** is red and
marked *Overdue*; one **still to come** is green and marked *Upcoming*.

**Skip overdue** is for a dose the clinic is no longer going to chase — the
parent had it given elsewhere, or the family has moved away. It asks **why**,
and that reason is recorded against your name in **Reports → Cancellations**,
like any other cancellation. The dose comes off the call list for good and the
patient's **next** dose takes its place on the screen, so the desk is left
looking at what it can still act on. Only a dose already overdue can be skipped
— one still to come is a dose the clinic fully means to give.

**Mark reminded** records that the desk followed up by phone; on a combined row
it covers everything the row shows. With **Reminders on WhatsApp** on
(**Settings → Features**), tick rows — or **Tick all not reminded** — and click
**Send WhatsApp reminder** to send them all at once: one message per patient,
naming everything due. Each row is then marked *WhatsApp sent*. A row without a
phone number cannot be ticked, and the same reminder is not sent twice in a day.

---

# 20. Pediatrics

Optional — off by default, same as Diagnostics. Switched on from **Settings
→ Features**; the nav button appears immediately, no restart needed. The
patient panel sits above three tabs — **Growth**, **Care**, **Immunization**
— one task per tab. A fourth, **Lab results**, shows to **Doctor** and **Admin**
logins once Pathology Lab is on.

## Growth

![Pediatrics — Growth, explained](images/pediatrics-growth-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **+ Record growth** | Logs one measurement — weight, height, head circumference |
| 2 | **Chart** | Switches which of the three the chart below plots, against an approximate reference line — not a percentile chart |
| 3 | **History** | Every measurement on record for this child, most recent included |

## Care

Procedure billing and vaccination, landing on the same running bill.

![Pediatrics — Care, explained](images/pediatrics-care-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **+ Add procedure** | Bills a procedure from the shared Procedure Master |
| 2 | **+ Record vaccination** | Gives a dose — vaccine type from Vaccine Master, brand and price from Pharmacy stock, never typed |
| 3 | **Bill items** | The running bill — procedures and vaccine doses together |

**Previous vaccination history**, further down the same tab, lists doses
already on record — separate from what is still sitting on the bill above
— with its own **Print** button for a vaccination certificate and a
**Clear patient** for moving straight to the next child.

> ### A dose is not "given" until the bill is saved
>
> Recording a dose here only adds it to the running bill, the same as
> adding a procedure. Nothing is written to this child's vaccination record
> until that bill is actually saved — clicking **Clear**, or simply moving
> on without saving, drops it with nothing left behind. A free dose still
> needs a saved bill, at ₹0, to actually count as given.

## Immunization

This child's own doses, checked off against Vaccine Master's recommended
ages.

![Pediatrics — Immunization, explained](images/pediatrics-immunization-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Given / Overdue / Due soon / Upcoming** | Counts across every vaccine on Vaccine Master for this child, worked out from their date of birth |
| 2 | **The card** | One row per vaccine and dose. **Record** — shown only on rows that still need it — opens the same popup as Care's Record vaccination, pre-selected to that row |

> A patient with no date of birth on file has nothing to compare a
> recommended age against, so every not-yet-given row reads **Upcoming**
> regardless of the child's actual age — set a date of birth on the patient
> record to see real Overdue and Due soon rows.

---

# 21. Pathology Lab

Optional — off by default. Switched on from **Settings → Features**; the
nav button appears immediately, no restart needed. The patient screen and
its own master screen are separate nav entries, grouped under one
collapsible **Pathology Lab** header in the sidebar — the same shape as
Pharmacy.

## Orders

| Control | What it is for |
|---|---|
| **Add report** | Add one report at a time — or **apply a package** instead, for a bundle billed at its own price |
| **Mark sample collected** | Records that the specimen has actually been taken (shown only until it is) |
| **Test** dropdown | Which test you are entering, and where each one stands |
| **Save and continue** | Saves the test on screen and moves to the next one still waiting |
| **Verify** | Releases the report, once every test is filled in or cancelled (gone once verified) |
| **Print report** | The lab report, once the order is verified. An order with more than one test opens a window to tick which tests to print, and whether each starts a new page |
| **Header** | Whether the clinic's letterhead and footer print on this one copy. Starts where **Settings → Document branding → Header** is set; untick it for a copy going onto pre-printed letterhead paper. Shown once the order is verified |

The screen works in three steps, shown across the top: **Patient**, then
**Order**, then **Results**. Tests ordered from Diagnostics, the Dentist or a
doctor are listed under **Waiting for the lab** on the first step — click one
and it opens that patient's order straight at result entry, so you do not have
to type a name you may not have. Otherwise, type a name or phone number under
**Or find a patient**. The step you are on is highlighted, a finished one shows
a tick and its patient or order number — click it to go back — and a step not
reached yet is shown dashed.

Results are entered **one test at a time**. Pick the test from the dropdown —
it tells you where each one stands, `8 of 22`, `done`, `not reported` — fill it
in, and press **Save and continue** (F8). That saves **only that test** and
moves you to the next one still waiting. A test you have typed into but not
saved is marked `• unsaved`, and leaving the order warns you once.

A saved order moves through **Ordered → Sample Collected → Result
Entered → Verified → Completed**. **Verify** needs every test either filled in
or cancelled; **Print report** stays greyed out until the order is verified.

### Printing some of the tests

When an order has more than one test with results, **Print report** opens a
small window listing them, all ticked:

- **Print all** prints the whole order in one PDF, exactly as before — tests the
  lab could not report included, under **Not reported**.
- Untick the tests you do not want and the button reads **Print 2 of 3**: only
  the ticked tests print. The **Not reported** list is left off a print like this.
- **Start each test on a new page** (off to begin with, and only with two or more
  ticked) prints each test as a report of its own: the patient's details at the
  top, the signature at the end and its own page count — **Page 1 of 2** counts
  that test's pages — so the pages can be handed to different doctors. Off, the
  tests run on one after another.

It is always one PDF, whichever you choose. An order with one test prints
straight away, with no window. The same window opens from **Print** on a
patient's **Lab results** in the other departments and on the Dentist's **Lab
tests** tab.

> Each analyte shows the reference range for **this patient** — matched to
> their age and sex — before you type anything, so you can check a value
> as you enter it. A result outside its range flags itself automatically,
> H or L beside the value, the moment it is saved.

### Results that are words, not numbers

A peripheral smear, a platelet comment, a blood group — these are reported in
sentences. Where the laboratory has written its standard sentences down, the
row shows a **Phrases** button: click it, pick the one that matches the slide,
and it fills the box. You can edit it afterwards, and you can ignore the list
entirely and type whatever the slide actually shows — the box is ordinary text.

> One phrase in the list may be marked **"Fits this patient"**. That means the
> laboratory paired it with a band of another result — the red-cell wordings
> are paired with haemoglobin — and the value already entered on **this order**
> falls in that band. It is a prompt, not an answer. The slide decides.
>
> So enter the numbers on a blood count before the smear and the list arrives
> already narrowed. Enter them afterwards and nothing is marked, which costs
> you nothing but the hint.

The phrases themselves are edited in **Masters → Lab analytes** → pick the
analyte → **Standard phrases** — see [Master](#master) below.

### The summary at the end of a test

Under each test's results is a **Summary** box: how the test reads overall. It is
optional, is saved with the results by **Save and continue**, and prints as
**Summary** at the end of that test. Fill it in any of three ways:

- **Type it.**
- **Ready summaries** — pick from that test's own list, such as "Widal test
  negative." Pick more than one and each goes on its own line.
- **Suggest** — writes one from the results you have entered: what is outside
  this patient's reference range, and whether the rest is within it. For a
  peripheral smear it puts the phrases you picked together as RBC, WBC and
  Platelets.

Whatever is in the box can be edited before you save, and neither button removes
what you typed. Correct a result and press **Suggest** again, and the earlier
suggestion is replaced.

> **Suggest** only says what the numbers show. It never names a condition — read
> it before you save, as you would anything going out on a report.

Changing the summary after the order is verified asks for a reason, the same as
changing a result.

### When the analyser could not read a number

Some results come off the machine as a limit rather than a figure: **< 148**
when the sample was below what the analyser can detect, **> 1000** when it was
above the range the machine reads. Type them into the Result box exactly like
that, with the `<` or `>`. They print on the report as you typed them.

These flag too, but only when there is no doubt. If the whole range you are
comparing against sits above 148, then **< 148** is Low and the report says
so. If the limit falls inside the range — **< 500** against 211 to 911 — the
result could be normal or low and nobody can tell which, so it is left
unflagged rather than guessed at.

A numeric analyte will not take words. Type "not run" into one and the screen
tells you it wants a number; to record that a test could not be done, cancel
it instead (below).

### A test that says "not set up"

Every test on the order is in the **Test** list. One marked **not set up** has no
analytes, so there is nothing to type a result into. Do not cancel it: open
**Masters → Lab reports**, edit that test and add its analytes, then come back
and press **Check again**. Its boxes appear on the same order.

## When a test cannot be reported

A haemolysed sample, too little of it, a run that failed — it happens, and the
patient has already paid for the test. Click **Cancel test** on that panel and
say why. The button is on each panel's heading until the order is verified.

Three things then happen, and none of them are optional:

- The test's price **comes off the order**, and the screen tells you how much.
- The report prints it under **NOT REPORTED**, with the reason you gave, so a
  patient holding the receipt can account for every test on it.
- The cancellation goes into **Reports → Cancellations** with your name, the
  time, the reason and the amount.

A test that already has results cannot be cancelled until they are taken
back: clear the boxes, press **Save and continue** to store that, and the
**Cancel test** button comes back. Clearing and saving is also how you undo a
result typed against the wrong test. Once an order is **verified** its report has gone out, so
nothing on it can be cancelled any more. Tests a dentist ordered are cancelled
on the dental case instead, not here.

### Correcting a report that has already gone out

A verified report can still be corrected — a value read off the wrong line is
usually spotted after the print, not before. Open the order, pick the test,
change what is wrong and press **Correct this result**. Because the patient
already has that report, the screen asks **why**: the reason, your name, the
time and exactly what changed are written to the audit log, where you can
read them under **Reports → Cancellations**. Print the report again
afterwards — the copy the patient is holding is the old one.

The order stays **Verified**; correcting it does not put it back in the lab's
queue. A test still cannot be *cancelled* once the report is out, so that
button is not offered.

> An order will not verify while a test is neither filled in nor cancelled —
> it names the ones still waiting. A report that quietly leaves out a test the
> patient paid for is the one thing this prevents.

## Waiting for the lab

Tests billed elsewhere arrive here under **Waiting for the lab** — patient, order
number, tests, where they came **From** and status — until they are verified.
Click one to open the patient's order, then collect the sample, enter and verify
the results as usual.

**From Diagnostics.** Tests billed at the **Diagnostics** desk (when both modules
are on) show *Diagnostics · DX00031 · paid there*. They were paid on that bill:
the order shows *Paid at Diagnostics*, its tests cannot be changed here, its
receipt reads *PAID ON DIAGNOSTICS BILL*, and it is left out of the lab's takings.
The Diagnostics desk sees *sample collected* and *results ready* on its bill. A
test you mark **not reported** is not refunded here — the desk takes it off the
bill.

**From the Dentist.** Tests a dentist orders from the **Dentist** screen are
**paid on the dental bill**, not here: the order shows *On dental
case*, its tests and price cannot be changed at the lab, its receipt reads
*CHARGED TO DENTAL CASE*, and it is left out of the lab's takings so the money
is counted once. The dentist sees the results as soon as they are verified.

## Master

Analyte, Report and Package masters, on their own nav entry so a large
catalogue does not crowd the patient screen above.

![Pathology Lab — Master, explained](images/pathology-lab-master-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Search** | By name or category |
| 2 | **+ New analyte** | Name, category, units, **method**, result type (numeric or text), reference ranges and **standard phrases** |
| 3 | **The grid** | A set of common analytes is preloaded — hematology, biochemistry, thyroid, infection screens and more, editable from here |

**Standard phrases** sits below the reference ranges, for an analyte reported in
words. Each phrase is the exact sentence that should reach the report. **Suggested
when** is optional: name another analyte and a band of it, and the phrase is
marked as the likely one once that analyte has been entered on the same order —
which is how a laboratory's own sheet pairs each red-cell wording with the
haemoglobin it belongs to. Leave it on **Always offered** for a phrase nothing
predicts, such as a platelet comment. Reorder them with **Sort order**, retire
one with **Active**, and the counter sees the result straight away.

A report needs **at least one analyte** before it can be saved as active. One made
earlier without any is marked **no analytes, so no result can be entered** in the
**Lab reports** list.

**Ready summaries** are kept per test, in **Masters → Lab reports** → open the test →
**Ready summaries** at the bottom. Add, edit, reorder with the arrows, or switch one off
with **Active**. Common tests come with a few to start from; have your pathologist check
the wording before you rely on them.

> The preloaded smear phrases came from a working laboratory, capitals and all.
> Reword them to match your own reporting — your wording is kept when the
> catalogue is reloaded.

**Method** is how the analyte is measured — "Diazonium", "Dipstick/Peroxidase". It prints
under the analyte's name on **Format B** reports (Settings → Document branding → Lab report
format) and is left out entirely when blank, so filling it in changes nothing until you
choose that format. Worth setting if you are accredited: the method has to appear on the
report, and two laboratories measuring the same analyte different ways can report different
numbers for the same sample.

**Category** does double duty on Format B: a test's category becomes its
`DEPARTMENT OF ...` heading, and the analytes' own categories become sub-headings inside a
panel whose analytes span more than one (the physical and chemical halves of a urine
examination). A panel whose analytes all share one category prints as a flat list.

**Format C** is a third choice, taken from another laboratory's sheets: a ruled box of patient
and billing details at the top, one ruled column header, each test under a centred department
heading, and `****** END OF REPORT ******` above the technician and pathologist sign-off. It is
set in a serif typeface throughout. Pick it in **Settings → Document branding → Lab report
format**. The doctor who signs it comes from the lab signatory you set in Settings; leave that
blank and the report is not signed.

**Department** on a report is the laboratory section it is reported from — Biochemistry,
Hematology, Clinical Pathology, Immunology and so on. **Format B** prints it as the
`DEPARTMENT OF ...` heading above the test. Leave it blank and the department your category
implies is used instead, shown greyed in the box; set it only where your lab works the sample
somewhere else. It is a separate field from **Category** because the two are different
questions: the category is how you find the test when ordering, and can be as detailed as you
like (Thyroid, Vitamins, Cardiac), while the department is where the sample is actually run and
there are only a handful. Any text is accepted, so a department not on the list can still be
named.

**Report Master** bundles analytes into one billable report — the CBC seen
above, for instance, bundles Hemoglobin, Total Leukocyte Count and more.
**Package Master** bundles reports into one flat-priced package, the same
"price wins over the sum of its parts" rule Dentist packages already
follow.

---

# 22. General Master

Not a module of its own — the shared configuration behind
[Pediatrics](#20-pediatrics) and [the Dentist screen](#18-the-dentist-screen),
on one nav entry so a vaccine list and a procedure list are never
maintained twice. Pathology Lab keeps its own separate Master screen
(above) since its analyte/report/package shape shares nothing with
Procedure.

## Vaccine Master

Only shown once Pediatrics is on.

![General Master — Vaccine Master, explained](images/general-master-vaccines-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **+ New vaccine** | Name, dose number, recommended age in days, category |
| 2 | **The grid** | The WHO/UIP schedule is preloaded — edit or deactivate rather than delete once a dose has actually been given to somebody |

## Procedures

Shared by Pediatrics and Dentist rather than each keeping a separate list.

![General Master — Procedures, explained](images/general-master-procedures-annotated.png)

| | Control | What it is for |
|---|---|---|
| 1 | **Department** | One procedure list, filtered by which specialty bills it — Pediatrics, Dentist, or General for anything shared between them |
| 2 | **+ New procedure** | Name, category, price |
| 3 | **The grid** | Filtered to whichever department pill above is selected |

## Dental Replacements, Anesthesia Types, Dental Packages

Only shown once Dentist is on — three more masters behind the same screen,
each the same shape as Procedures above: a search, a **+ New** button, an
editable grid.

![General Master — Dental Replacements](images/general-master-dental.png)

**Dental Replacements** (crowns, bridges, dentures, implants) and
**Anesthesia Types** are picked from directly on the Dentist screen's own
Treatment tab. **Dental Packages** bundle procedures into one flat-priced
package — see [the Dentist screen](#18-the-dentist-screen) for how a case
is opened against either a procedure or a package.

---

# 23. Gynecology

Optional — off by default. Switched on from **Settings → Features**.

> ### Who sees what
>
> Every login except **Reception** can open Gynecology — the front desk can find the patient, start a
> pregnancy, enter dates and visit readings, tick the checklist, record a birth
> and print the card.
>
> The **confidential details are for doctors** — logins with the **Doctor** or
> **Admin** role:
>
> - abortions / miscarriages, contraception, past history and background notes
> - the doctor's risk notes on a pregnancy
> - antenatal visit notes
> - a **miscarriage** or **other** outcome, and outcome notes
>
> For every other login the server leaves these out entirely — the fields are
> not offered, the background reads *G3 P1 L1* without the abortion count, a
> pregnancy with a confidential outcome shows only as **Ended**, and the
> printed card leaves them off. Saving from another login never changes or
> clears what a doctor entered. Only a doctor can record a miscarriage or other
> outcome, or reopen or delete a pregnancy that has one. Fields marked
> *(doctor only)* on the screen are these.
>
> Nothing from this screen appears on the shared Reminders list or goes out on
> WhatsApp.

**Every detail is optional** — record what the patient chooses to share.
There is no field anywhere for the sex of a baby before birth.

Search the patient at the top, the same as everywhere else. The record has
three parts.

## Background

| Field | Notes |
|---|---|
| **Gravida**, **Para**, **Living children**, **Abortions / miscarriages** | Shown as *G2 P1 L1 A0* once saved |
| **Previous caesareans** | Raises a risk flag |
| **Age at first period**, **Cycle length**, **Cycles regular** | |
| **Rh** | *Negative* raises a risk flag |
| **Contraception**, **Past history**, **Notes** | Free text |

**Save background**. The card folds to a one-line summary; **Edit** opens it again.

## Pregnancy

With no pregnancy open, give the **LMP** (first day of the last period) and/or
the **Due date by scan** — both optional — and click **Start pregnancy**. One
pregnancy is open at a time.

| What | How it is worked out |
|---|---|
| **Due date** | The scan's due date when given, otherwise 280 days after the LMP |
| **Weeks today** | From the due date, e.g. *13w 3d*, with the trimester |
| **Next visit** | From the latest visit |
| **Risk flags** | Only from what was recorded: age 35 or over, a previous caesarean, Rh negative, BP 140/90 or higher at the latest visit, Hb below 11. The doctor's own **risk notes** show beside them |

**Edit dates and risk notes** corrects the LMP or scan date later; everything
is worked out again.

### Checklist

The usual antenatal checklist, each with the weeks it belongs in and its dates
for this pregnancy: dating scan, booking blood tests, NT scan, two Td
injections, anomaly scan, glucose tolerance test and growth scan. Tick an item
when it is done. Each shows **Done**, **Due now**, **Overdue** or **Upcoming**.
It is a guide, not a rule.

### Visits

**+ Add visit**. Only the **date** is needed; everything else is optional —
weight, BP (written as `120/80`), fundal height, foetal heart rate,
presentation, oedema, urine albumin and sugar, Hb, notes and the **next visit**
date. Each visit shows the weeks of pregnancy on that day. **Edit** and
**Remove** on each row.

### Print antenatal card

A PDF for the patient to keep: due date, background, risk flags, the checklist
and every visit.

### Outcome

**Record outcome** closes the pregnancy: the date, and **Normal delivery**,
**Caesarean**, **Assisted delivery**, **Miscarriage** or **Other**. For a birth,
optionally the baby's sex and birth weight, and **Register the baby as a
patient** — this creates *Baby of {mother}*, born that day, on the mother's
phone number, which starts the baby's vaccine schedule in Pediatrics.

**Delete (entered by mistake)** removes a pregnancy and its visits.

## Earlier pregnancies

Ended pregnancies are listed underneath with their outcome, the baby's details
and the baby's patient number when registered. **Card** prints that
pregnancy's card; **Reopen** undoes an outcome recorded by mistake.

---

# 24. The phone version

Opened on a phone, the application shows the front desk in a phone's shape.
Computers and tablets keep the screens described in the rest of this guide;
nothing on them changes.

Along the bottom are tabs for **Queue**, **Patients** and **Appointments**
(Appointments only when it is switched on in Settings → Features), and
**More**.

| Tab | What it does |
|---|---|
| **Queue** | The day's tokens as a list, waiting first, with the date at the top and a chip for each doctor. Tap a token for its actions: **Take fee**, **Arrived**, **Complete**, **Reopen**, **Receipt** or **Token slip**, **Rx pad**, **Med bill**, WhatsApp, and **Cancel visit** (asks why). **+ Book visit** opens the same booking window as the desktop, filling the screen. |
| **Patients** | The register, searched as you type, and **+ New**. Tap a patient for their record: **Call**, **Edit details**, and their visits, lab results, medicine bills, diagnostic bills, vaccinations and in-patient stays, each folding open. The phone's Back button returns to the list. |
| **Appointments** | A day's appointments. Tap one for **Check in**, **Slip**, **Call**, the WhatsApp welcome, **Reschedule** and **Cancel appointment** (asks why). **+ Book appointment** opens booking as a screen of its own. |
| **More** | **Use desktop view**, **Dark theme**, **Change password**, **Sign out**. |

The fee, the concession and its reason, cancellations and their reasons work
exactly as on a computer: the same windows and the same rules.

Any other screen (the pharmacy counter, the consultation, the lab, reports,
settings and the rest) shows **Built for a computer**, with **Open desktop
view** and **Back to the front desk**. The consultation is not on the phone in
this version.

**Use desktop view** keeps that phone on the full desktop screens. A **Phone
view** button in the bottom corner switches it back. The choice is kept on that
phone only.

A Reception login sees the same three tabs on a phone, and nothing else.
