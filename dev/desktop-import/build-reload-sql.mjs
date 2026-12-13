// Builds reload-<clinic>.sql: replaces a clinic's OPD + pharmacy data online with a fresh copy
// of its desktop (HMS_WPF) SQLite database. For a clinic that kept working on the desktop after a
// first migration: the desktop file is complete (every bill, visit, patient and stock movement
// since day one), so reloading all of it is exact - stock on hand, edited patients and the number
// counters come across too, which an "insert only the new rows" delta would miss.
//
// Usage:  node dev/desktop-import/build-reload-sql.mjs <ShivayaanHMS.db> <out.sql>
// Then:   psql ... -v clinic=<clinic code> -v dryrun=1 -f <out.sql>   (rehearse, rolls back)
//         psql ... -v clinic=<clinic code> -f <out.sql>               (for real, after a backup)
//
// The SQL refuses to run (and changes nothing) when the online clinic has anything the desktop
// file does not: a patient, visit, bill or stock entry number the desktop never issued, or a row
// in any other module (vaccination, lab, appointments, IP...) pointing at these patients, visits,
// medicines or batches. Those mean the clinic has started working online, and a reload would
// lose that work. See dev/desktop-import/README.md.
import { DatabaseSync } from 'node:sqlite';
import { writeFileSync } from 'node:fs';

const [dbPath, outPath] = process.argv.slice(2);
if (!dbPath || !outPath) { console.error('usage: build-reload-sql.mjs <desktop.db> <out.sql>'); process.exit(2); }
const db = new DatabaseSync(dbPath, { readOnly: true });

// ── value formatting ───────────────────────────────────────────────────────
const q = v => `'${String(v).replace(/'/g, "''")}'`;
const val = (v, type) => {
  if (v === null || v === undefined) return 'NULL';
  switch (type) {
    case 'uuid': return v === '' ? 'NULL' : q(String(v).toLowerCase());
    case 'ts': return v === '' ? 'NULL' : q(String(v).replace(/(\.\d{6})\d+$/, '$1'));
    case 'bool': return Number(v) ? 'true' : 'false';
    case 'int': return String(Math.trunc(Number(v)));
    case 'num': return v === '' ? '0' : q(v);
    default: return q(v);
  }
};

// The product keys the online app keeps (Core/Entities.cs Product.KeyFor / NearKeyFor).
const norm = s => (s ?? '').trim().toLowerCase().split(' ').filter(Boolean).join(' ');
const squash = s => [...(s ?? '').toLowerCase()].filter(c => /[\p{L}\p{N}]/u.test(c)).join('');
const searchKey = p => `${norm(p.Name)}|${norm(p.Manufacturer)}|${norm(p.PackSize)}|${norm(null)}`;
const nearKey = p => `${squash(p.Name)}|${squash(p.Manufacturer)}|${squash(p.PackSize)}|${squash(null)}`;

// Desktop column → [online column type]. Audit user ids are dropped: they name desktop users.
const tables = {
  Doctors: { Id: 'uuid', Name: 'text', RegistrationNo: 'text', Speciality: 'text', Phone: 'text', ConsultationFee: 'num', IsActive: 'bool', OpdValidDays: 'int', Qualification: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  Products: { Id: 'uuid', Name: 'text', GenericName: 'text', Manufacturer: 'text', Composition: 'text', Storage: 'text', PackSize: 'text', DispensingUnit: 'int', UnitsPerPack: 'int', AllowLooseSale: 'bool', HsnCode: 'text', GstRate: 'num', Schedule: 'int', RackLocation: 'text', ReorderLevel: 'int', IsActive: 'bool', SearchKey: 'text', NearKey: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  VendorProductCodes: { Id: 'uuid', VendorProfile: 'text', Code: 'text', ProductId: 'uuid', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  Batches: { Id: 'uuid', ProductId: 'uuid', BatchNo: 'text', ExpiryDate: 'ts', Mrp: 'num', PurchaseRate: 'num', QtyOnHand: 'int', UnitsPerPack: 'int', SupplierName: 'text', SupplierInvoiceNo: 'text', FreePacks: 'int', PacksReceived: 'int', ReceivedOn: 'ts', IsProvisional: 'bool', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  StockEntries: { Id: 'uuid', EntryNo: 'text', EntryDate: 'ts', SupplierName: 'text', SupplierInvoiceNo: 'text', TotalAmount: 'num', Notes: 'text', ImportedFile: 'text', ImportProfile: 'text', NetAmount: 'num', DiscountPercent: 'num', IsProvisional: 'bool', EnteredBy: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  StockEntryItems: { Id: 'uuid', StockEntryId: 'uuid', ProductId: 'uuid', BatchNo: 'text', ExpiryDate: 'ts', Quantity: 'int', FreeQuantity: 'int', UnitsPerPack: 'int', PurchaseRate: 'num', Mrp: 'num', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  StockAdjustments: { Id: 'uuid', AdjustedOn: 'ts', BatchId: 'uuid', ProductId: 'uuid', ProductName: 'text', BatchNo: 'text', QuantityBefore: 'int', QuantityAfter: 'int', Reason: 'int', Notes: 'text', AdjustedBy: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  Patients: { Id: 'uuid', PatientNo: 'text', Name: 'text', Phone: 'text', Gender: 'int', Age: 'int', AgeMonths: 'int', DateOfBirth: 'ts', BloodGroup: 'text', GuardianName: 'text', Address: 'text', Allergies: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  Visits: { Id: 'uuid', VisitNo: 'text', TokenNo: 'int', ScheduledOn: 'ts', Status: 'int', PatientId: 'uuid', DoctorId: 'uuid', Complaint: 'text', Diagnosis: 'text', Notes: 'text', WeightKg: 'num?', BloodPressure: 'text', TemperatureF: 'num?', HeightCm: 'num?', HeartRateBpm: 'int?', Spo2Percent: 'int?', Fee: 'num', FeePaid: 'bool', FeeReceiptNo: 'text', FeePaidOn: 'ts', FeePaymentMode: 'int?', FeeTransactionNo: 'text', FollowUpOn: 'ts', FeeWaivedAgainstVisitId: 'uuid', FreeFollowUpUntil: 'ts', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  PrescriptionItems: { Id: 'uuid', VisitId: 'uuid', ProductId: 'uuid', MedicineName: 'text', Dosage: 'text', Frequency: 'text', Days: 'int', Quantity: 'int', Instructions: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  Sales: { Id: 'uuid', BillNo: 'text', BillDate: 'ts', PatientId: 'uuid', VisitId: 'uuid', CustomerName: 'text', DoctorName: 'text', GrossAmount: 'num', DiscountAmount: 'num', TaxableAmount: 'num', CgstAmount: 'num', SgstAmount: 'num', RoundOff: 'num', NetAmount: 'num', PaymentMode: 'int', Status: 'int', TransactionNo: 'text', IsTaxInvoice: 'bool', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
  SaleItems: { Id: 'uuid', SaleId: 'uuid', ProductId: 'uuid', BatchId: 'uuid', ProductName: 'text', BatchNo: 'text', ExpiryDate: 'ts', HsnCode: 'text', Quantity: 'int', UnitsPerPack: 'int', Mrp: 'num', DiscountPercent: 'num', GstRate: 'num', TaxableAmount: 'num', GstAmount: 'num', LineTotal: 'num', PackLabel: 'text', CreatedAt: 'ts', UpdatedAt: 'ts', IsDeleted: 'bool' },
};
const pgType = t => ({ uuid: 'uuid', ts: 'timestamp', bool: 'boolean', int: 'integer', 'int?': 'integer', num: 'numeric', 'num?': 'numeric', text: 'text' }[t]);
const fmt = (v, t) => t === 'num?' ? (v === null || v === '' ? 'NULL' : q(v)) : t === 'int?' ? (v === null || v === '' ? 'NULL' : val(v, 'int')) : val(v, t);

const rows = {};
for (const name of Object.keys(tables)) rows[name] = db.prepare(`select * from "${name}"`).all();
for (const p of rows.Products) { p.SearchKey = searchKey(p); p.NearKey = nearKey(p); }
for (const p of rows.Patients) { p.Phone ??= ''; p.AgeMonths ??= 0; }
const counters = db.prepare('select Name, Prefix, LastNumber from Counters where IsDeleted = 0').all();

// Two desktop medicines that the online key (which adds strength) would still call one.
const dupKeys = Object.entries(Object.groupBy(rows.Products.filter(p => !p.IsDeleted), p => p.SearchKey)).filter(([, g]) => g.length > 1);
if (dupKeys.length) { console.error('Duplicate medicine keys:', dupKeys.map(([k]) => k)); process.exit(1); }

// ── SQL ────────────────────────────────────────────────────────────────────
const out = [];
const w = s => out.push(s);
const order = ['Doctors', 'Products', 'VendorProductCodes', 'Batches', 'StockEntries', 'StockEntryItems', 'StockAdjustments', 'Patients', 'Visits', 'PrescriptionItems', 'Sales', 'SaleItems'];
const reloaded = order.filter(t => t !== 'Doctors');
const counts = Object.fromEntries(order.map(t => [t, rows[t].length]));

w(`-- Reload a clinic's OPD + pharmacy data from its desktop database.`);
w(`-- Generated ${new Date().toISOString().slice(0, 19)} from ${dbPath.split(/[\\/]/).pop()} by dev/desktop-import/build-reload-sql.mjs.`);
w(`-- Desktop rows: ${order.map(t => `${t} ${counts[t]}`).join(', ')}.`);
w(`--`);
w(`-- Rehearse (changes nothing):  psql ... -v clinic=<clinic code> -v dryrun=1 -f this.sql`);
w(`-- For real (backup first):    psql ... -v clinic=<clinic code> -f this.sql`);
w(`-- Stop the clinic's counter work while it runs (a minute); stop at the first error.`);
w(`\\set ON_ERROR_STOP on`);
w(`\\if :{?clinic}\n\\else\n\\echo 'Give the clinic code: -v clinic=<code>'\n\\quit\n\\endif`);
w(`BEGIN;`);
w(`SET LOCAL client_min_messages = notice;`);
w(`CREATE TEMP TABLE _clinic ON COMMIT DROP AS SELECT "Id" AS id, "ClinicName" AS name FROM "Tenants" WHERE lower("Slug") = lower(:'clinic');`);
w(`DO $$ BEGIN
  IF (SELECT count(*) FROM _clinic) <> 1 THEN RAISE EXCEPTION 'No clinic has the code given in -v clinic=...'; END IF;
  RAISE NOTICE 'Clinic: %', (SELECT name FROM _clinic);
END $$;`);
w(`CREATE FUNCTION pg_temp.rv() RETURNS bytea LANGUAGE sql AS $f$ SELECT decode(replace(gen_random_uuid()::text, '-', ''), 'hex') $f$;`);

// staging tables
for (const t of order) {
  const cols = tables[t];
  w(`\n-- ${t}: ${rows[t].length} rows`);
  w(`CREATE TEMP TABLE "d_${t}" (${Object.entries(cols).map(([c, ty]) => `"${c}" ${pgType(ty)}`).join(', ')}) ON COMMIT DROP;`);
  const names = Object.keys(cols);
  for (let i = 0; i < rows[t].length; i += 200) {
    const chunk = rows[t].slice(i, i + 200);
    w(`INSERT INTO "d_${t}" VALUES\n${chunk.map(r => `(${names.map(c => fmt(r[c], cols[c])).join(',')})`).join(',\n')};`);
  }
}
w(`\nCREATE TEMP TABLE d_counters (name text, prefix text, last integer) ON COMMIT DROP;`);
w(`INSERT INTO d_counters VALUES ${counters.map(c => `(${q(c.Name)},${q(c.Prefix)},${c.LastNumber})`).join(', ')};`);

// --diagnose: list what the safety check would object to, side by side with the desktop row that
// has the same number, then roll back. Read-only.
if (process.argv[4] === '--diagnose') {
  w(`
\\echo '== Patients online that the desktop file does not have (desktop_* = the desktop row with that number, if any)'
SELECT x."PatientNo", x."Name", x."Phone", x."CreatedAt", u."Username" AS created_by, d."Name" AS desktop_name, d."Phone" AS desktop_phone, d."CreatedAt" AS desktop_created
FROM "Patients" x LEFT JOIN "d_Patients" d ON d."PatientNo" = x."PatientNo" LEFT JOIN "Users" u ON u."Id" = x."CreatedByUserId"
WHERE x."TenantId" = (SELECT id FROM _clinic) AND NOT EXISTS (SELECT 1 FROM "d_Patients" d2
  WHERE d2."PatientNo" = x."PatientNo" AND regexp_replace(lower(d2."Name"), '[^a-z]', '', 'g') = regexp_replace(lower(x."Name"), '[^a-z]', '', 'g'))
ORDER BY 1;
\\echo '== Visits online that the desktop file does not have'
SELECT x."VisitNo", x."ScheduledOn", p."PatientNo", p."Name" AS patient, x."Fee", x."FeePaid", x."FeeReceiptNo", x."Status", x."CreatedAt", u."Username" AS created_by,
       d."ScheduledOn" AS desktop_scheduled, dp."Name" AS desktop_patient, d."FeeReceiptNo" AS desktop_receipt
FROM "Visits" x JOIN "Patients" p ON p."Id" = x."PatientId" LEFT JOIN "Users" u ON u."Id" = x."CreatedByUserId"
LEFT JOIN "d_Visits" d ON d."VisitNo" = x."VisitNo" LEFT JOIN "d_Patients" dp ON dp."Id" = d."PatientId"
WHERE x."TenantId" = (SELECT id FROM _clinic) AND NOT EXISTS (SELECT 1 FROM "d_Visits" d2
  WHERE d2."VisitNo" = x."VisitNo" AND d2."ScheduledOn"::date = x."ScheduledOn"::date)
ORDER BY 1;
\\echo '== Bills online that the desktop file does not have'
SELECT x."BillNo", x."BillDate", x."CustomerName", x."NetAmount", x."Status", x."CreatedAt", u."Username" AS created_by,
       (SELECT count(*) FROM "SaleItems" i WHERE i."SaleId" = x."Id") AS lines,
       d."BillDate" AS desktop_date, d."CustomerName" AS desktop_customer, d."NetAmount" AS desktop_amount
FROM "Sales" x LEFT JOIN "Users" u ON u."Id" = x."CreatedByUserId" LEFT JOIN "d_Sales" d ON d."BillNo" = x."BillNo"
WHERE x."TenantId" = (SELECT id FROM _clinic) AND NOT EXISTS (SELECT 1 FROM "d_Sales" d2
  WHERE d2."BillNo" = x."BillNo" AND d2."BillDate"::date = x."BillDate"::date AND d2."NetAmount" = x."NetAmount")
ORDER BY 1;
\\echo '== Stock entries online that the desktop file does not have'
SELECT x."EntryNo", x."EntryDate", x."SupplierName", x."NetAmount", x."CreatedAt", d."EntryDate" AS desktop_date
FROM "StockEntries" x LEFT JOIN "d_StockEntries" d ON d."EntryNo" = x."EntryNo"
WHERE x."TenantId" = (SELECT id FROM _clinic) AND NOT EXISTS (SELECT 1 FROM "d_StockEntries" d2
  WHERE d2."EntryNo" = x."EntryNo" AND d2."EntryDate"::date = x."EntryDate"::date)
ORDER BY 1;
\\echo '== Online counters, and the highest numbers online vs in the desktop file'
SELECT c."Name", c."LastNumber" AS online_counter, d.last AS desktop_counter FROM "Counters" c LEFT JOIN d_counters d ON d.name = c."Name"
WHERE c."TenantId" = (SELECT id FROM _clinic) ORDER BY 1;
\\echo '== Latest activity online'
SELECT 'patient' AS what, max("CreatedAt") FROM "Patients" WHERE "TenantId" = (SELECT id FROM _clinic)
UNION ALL SELECT 'visit', max("CreatedAt") FROM "Visits" WHERE "TenantId" = (SELECT id FROM _clinic)
UNION ALL SELECT 'bill', max("CreatedAt") FROM "Sales" WHERE "TenantId" = (SELECT id FROM _clinic);
ROLLBACK;
\\echo 'Read-only check finished; nothing changed.'
`);
  writeFileSync(outPath, out.join('\n') + '\n', 'utf8');
  console.log(`wrote ${outPath} (diagnose)`);
  process.exit(0);
}

// Records entered online that the user has seen (with the --diagnose script) and agreed may go:
// -v discard='P00123,V00120,INV00456'. Only these numbers are excused from the check below, each
// must exist online, and each is written to the audit log before the reload removes it.
w(`
\\if :{?discard}
CREATE TEMP TABLE _discard ON COMMIT DROP AS SELECT DISTINCT upper(trim(x)) AS no FROM unnest(string_to_array(:'discard', ',')) x WHERE trim(x) <> '';
\\else
CREATE TEMP TABLE _discard (no text) ON COMMIT DROP;
\\endif
DO $$
DECLARE t uuid := (SELECT id FROM _clinic); missing text;
BEGIN
  SELECT string_agg(no, ', ') INTO missing FROM _discard d
  WHERE NOT EXISTS (SELECT 1 FROM "Patients" x WHERE x."TenantId" = t AND x."PatientNo" = d.no)
    AND NOT EXISTS (SELECT 1 FROM "Visits" x WHERE x."TenantId" = t AND x."VisitNo" = d.no)
    AND NOT EXISTS (SELECT 1 FROM "Sales" x WHERE x."TenantId" = t AND x."BillNo" = d.no)
    AND NOT EXISTS (SELECT 1 FROM "StockEntries" x WHERE x."TenantId" = t AND x."EntryNo" = d.no);
  IF missing IS NOT NULL THEN RAISE EXCEPTION 'discard lists numbers this clinic does not have online: %', missing; END IF;
END $$;`);

// safety checks
w(`
-- ── Refuse if the clinic has started working online ─────────────────────────
DO $$
DECLARE t uuid := (SELECT id FROM _clinic); n_p int; n_v int; n_s int; n_e int; r record; n bigint; problems text := '';
BEGIN
  -- Same number AND the same person / day: a number the desktop issued to someone else is a
  -- different record that happens to share it, and counts as online-only.
  SELECT count(*) INTO n_p FROM "Patients" x WHERE x."TenantId" = t AND x."PatientNo" NOT IN (SELECT no FROM _discard) AND NOT EXISTS (SELECT 1 FROM "d_Patients" d
    WHERE d."PatientNo" = x."PatientNo" AND regexp_replace(lower(d."Name"), '[^a-z]', '', 'g') = regexp_replace(lower(x."Name"), '[^a-z]', '', 'g'));
  SELECT count(*) INTO n_v FROM "Visits" x WHERE x."TenantId" = t AND x."VisitNo" NOT IN (SELECT no FROM _discard) AND NOT EXISTS (SELECT 1 FROM "d_Visits" d
    WHERE d."VisitNo" = x."VisitNo" AND d."ScheduledOn"::date = x."ScheduledOn"::date);
  SELECT count(*) INTO n_s FROM "Sales" x WHERE x."TenantId" = t AND x."BillNo" NOT IN (SELECT no FROM _discard) AND NOT EXISTS (SELECT 1 FROM "d_Sales" d
    WHERE d."BillNo" = x."BillNo" AND d."BillDate"::date = x."BillDate"::date AND d."NetAmount" = x."NetAmount");
  SELECT count(*) INTO n_e FROM "StockEntries" x WHERE x."TenantId" = t AND x."EntryNo" NOT IN (SELECT no FROM _discard) AND NOT EXISTS (SELECT 1 FROM "d_StockEntries" d
    WHERE d."EntryNo" = x."EntryNo" AND d."EntryDate"::date = x."EntryDate"::date);
  IF n_p + n_v + n_s + n_e > 0 THEN
    problems := format('online only (not in the desktop file): %s patients, %s visits, %s bills, %s stock entries. ', n_p, n_v, n_s, n_e);
  END IF;
  -- Stock online that the desktop never had: a batch whose medicine + batch number is not in the file.
  SELECT count(*) INTO n FROM "Batches" b JOIN "Products" p ON p."Id" = b."ProductId"
  WHERE b."TenantId" = t AND NOT b."IsDeleted" AND b."Id" NOT IN (SELECT "Id" FROM "d_Batches")
    AND (p."SearchKey", lower(b."BatchNo")) NOT IN (SELECT dp."SearchKey", lower(db."BatchNo") FROM "d_Batches" db JOIN "d_Products" dp ON dp."Id" = db."ProductId");
  IF n > 0 THEN problems := problems || format('%s batches of stock not in the desktop file; ', n); END IF;
  -- Any other table pointing at the rows about to be replaced.
  FOR r IN
    SELECT c.conrelid::regclass::text AS child, a.attname AS col
    FROM pg_constraint c JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
    WHERE c.contype = 'f'
      AND c.confrelid::regclass::text IN (${reloaded.map(t => `'"${t}"'`).join(', ')})
      AND c.conrelid::regclass::text NOT IN (${reloaded.map(t => `'"${t}"'`).join(', ')})
  LOOP
    EXECUTE format('SELECT count(*) FROM %s WHERE "TenantId" = $1 AND %I IS NOT NULL', r.child, r.col) INTO n USING t;
    IF n > 0 THEN problems := problems || format('%s rows in %s.%s; ', n, r.child, r.col); END IF;
  END LOOP;
  IF problems <> '' THEN
    RAISE EXCEPTION 'Not reloaded - the clinic has data online that the desktop file does not: %', problems
      USING HINT = 'The clinic has started using the online system. Do not reload; ask for a delta instead.';
  END IF;
END $$;

-- ── Online state before ─────────────────────────────────────────────────────
SELECT 'before' AS "when", ${reloaded.map(t => `(SELECT count(*) FROM "${t}" WHERE "TenantId" = (SELECT id FROM _clinic)) AS "${t}"`).join(', ')};

-- ── Doctors: keep the online ones (they may have been edited online); match by id, then by name ──
CREATE TEMP TABLE _doc ON COMMIT DROP AS
SELECT d."Id" AS desk_id,
       COALESCE(
         (SELECT o."Id" FROM "Doctors" o WHERE o."TenantId" = (SELECT id FROM _clinic) AND o."Id" = d."Id"),
         (SELECT o."Id" FROM "Doctors" o WHERE o."TenantId" = (SELECT id FROM _clinic) AND NOT o."IsDeleted"
            AND regexp_replace(regexp_replace(lower(o."Name"), '[^a-z]', '', 'g'), '^dr', '') = regexp_replace(regexp_replace(lower(d."Name"), '[^a-z]', '', 'g'), '^dr', '')
          ORDER BY o."CreatedAt" LIMIT 1)) AS online_id, false AS added
FROM "d_Doctors" d;
UPDATE _doc SET added = true,
       online_id = CASE WHEN EXISTS (SELECT 1 FROM "Doctors" o WHERE o."Id" = desk_id) THEN gen_random_uuid() ELSE desk_id END
WHERE online_id IS NULL;
INSERT INTO "Doctors" ("Id","Name","RegistrationNo","Speciality","Phone","ConsultationFee","IsActive","OpdValidDays","Qualification","CreatedAt","UpdatedAt","IsDeleted","TenantId","RowVersion")
SELECT m.online_id, d."Name", d."RegistrationNo", d."Speciality", d."Phone", d."ConsultationFee", d."IsActive", d."OpdValidDays", d."Qualification", d."CreatedAt", d."UpdatedAt", d."IsDeleted", (SELECT id FROM _clinic), pg_temp.rv()
FROM "d_Doctors" d JOIN _doc m ON m.desk_id = d."Id" WHERE m.added;

-- ── Online entries the user agreed to discard: shown, and written to the audit log ──
CREATE TEMP TABLE _gone_online ON COMMIT DROP AS
SELECT 'Patient' AS kind, x."Id", x."PatientNo" AS no, x."Id" AS patient_id, x."Name" AS patient, 0::numeric AS amount, x."CreatedAt"
FROM "Patients" x WHERE x."TenantId" = (SELECT id FROM _clinic) AND x."PatientNo" IN (SELECT no FROM _discard)
UNION ALL
SELECT 'Visit', x."Id", x."VisitNo", x."PatientId", p."Name", CASE WHEN x."FeePaid" THEN x."Fee" - x."FeeConcession" ELSE 0 END, x."CreatedAt"
FROM "Visits" x JOIN "Patients" p ON p."Id" = x."PatientId" WHERE x."TenantId" = (SELECT id FROM _clinic) AND x."VisitNo" IN (SELECT no FROM _discard)
UNION ALL
SELECT 'Bill', x."Id", x."BillNo", x."PatientId", x."CustomerName", x."NetAmount", x."CreatedAt"
FROM "Sales" x WHERE x."TenantId" = (SELECT id FROM _clinic) AND x."BillNo" IN (SELECT no FROM _discard)
UNION ALL
SELECT 'Stock entry', x."Id", x."EntryNo", NULL, '', x."NetAmount", x."CreatedAt"
FROM "StockEntries" x WHERE x."TenantId" = (SELECT id FROM _clinic) AND x."EntryNo" IN (SELECT no FROM _discard);
SELECT kind, no, patient, amount, "CreatedAt" AS entered_online FROM _gone_online ORDER BY kind, no;
INSERT INTO "AuditLog" ("Id","At","By","Module","Action","RecordId","Reference","PatientId","PatientName","Amount","Reason","TenantId","RowVersion","CreatedAt","IsDeleted")
SELECT gen_random_uuid(), now()::timestamp, 'desktop reload', 'Migration', kind || ' removed',
       g."Id", g.no, g.patient_id, COALESCE(g.patient, ''), g.amount,
       'Entered online before the clinic moved; not in the desktop data that replaced it (desktop reload, discarded on the owner''s instruction).',
       (SELECT id FROM _clinic), pg_temp.rv(), now()::timestamp, false
FROM _gone_online g;

-- ── Take out the old copy ───────────────────────────────────────────────────
DELETE FROM "SaleItems"         WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "Sales"             WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "PrescriptionItems" WHERE "TenantId" = (SELECT id FROM _clinic);
UPDATE "Visits" SET "FeeWaivedAgainstVisitId" = NULL WHERE "TenantId" = (SELECT id FROM _clinic) AND "FeeWaivedAgainstVisitId" IS NOT NULL;
DELETE FROM "Visits"            WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "Patients"          WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "StockAdjustments"  WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "StockEntryItems"   WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "StockEntries"      WHERE "TenantId" = (SELECT id FROM _clinic);
DELETE FROM "Batches"           WHERE "TenantId" = (SELECT id FROM _clinic);
-- Medicines: only those the desktop file also has (same id, or same name/maker/pack). One the
-- clinic added online and never stocked stays, untouched.
CREATE TEMP TABLE _gone ON COMMIT DROP AS
SELECT p."Id" FROM "Products" p
WHERE p."TenantId" = (SELECT id FROM _clinic)
  AND (p."Id" IN (SELECT "Id" FROM "d_Products")
       OR (NOT p."IsDeleted" AND p."SearchKey" IN (SELECT "SearchKey" FROM "d_Products" WHERE NOT "IsDeleted")));
DELETE FROM "VendorProductCodes" WHERE "TenantId" = (SELECT id FROM _clinic) AND ("ProductId" IN (SELECT "Id" FROM _gone) OR "Id" IN (SELECT "Id" FROM "d_VendorProductCodes"));
DELETE FROM "Products"          WHERE "Id" IN (SELECT "Id" FROM _gone);
SELECT count(*) AS online_only_medicines_kept FROM "Products" WHERE "TenantId" = (SELECT id FROM _clinic);
`);

// Ids: the desktop's own, so a later reload finds the same rows - unless another clinic already
// holds that id (a rehearsal copy, say), in which case the row gets a new one and every link to it
// follows through the map. Built after the clinic's old copy is gone, so any id still found belongs
// to someone else.
for (const t of reloaded) {
  w(`CREATE TEMP TABLE "m_${t}" ON COMMIT DROP AS
SELECT d."Id" AS old, CASE WHEN EXISTS (SELECT 1 FROM "${t}" o WHERE o."Id" = d."Id") THEN gen_random_uuid() ELSE d."Id" END AS new FROM "d_${t}" d;
CREATE UNIQUE INDEX ON "m_${t}" (old);`);
}
w(`SELECT ${reloaded.map(t => `(SELECT count(*) FROM "m_${t}" WHERE old <> new) AS "${t}"`).join(', ')}; -- ids changed because another clinic had them`);
const fkTarget = { Id: null, ProductId: 'Products', BatchId: 'Batches', StockEntryId: 'StockEntries', PatientId: 'Patients', VisitId: 'Visits', SaleId: 'Sales', FeeWaivedAgainstVisitId: 'Visits' };
const mapped = (t, c) => {
  const target = c === 'Id' ? t : fkTarget[c];
  return target ? `COALESCE((SELECT new FROM "m_${target}" WHERE old = d."${c}"), d."${c}")` : `d."${c}"`;
};

// inserts
for (const t of reloaded) {
  const cols = Object.keys(tables[t]);
  const sel = cols.map(c => t === 'Visits' && c === 'DoctorId' ? '(SELECT online_id FROM _doc WHERE desk_id = d."DoctorId")' : mapped(t, c));
  const extraCols = t === 'Visits' ? ['TokenCode', 'FeeConcession'] : [];
  const extraVals = t === 'Visits' ? ['d."TokenNo"::text', '0'] : [];
  // Visits point at each other (a review at the paid visit): put that link back after all are in.
  const fixSelf = t === 'Visits';
  w(`INSERT INTO "${t}" (${[...cols, ...extraCols, 'TenantId', 'RowVersion'].map(c => `"${c}"`).join(',')})
SELECT ${[...sel.map((s, i) => fixSelf && cols[i] === 'FeeWaivedAgainstVisitId' ? 'NULL' : s), ...extraVals, '(SELECT id FROM _clinic)', 'pg_temp.rv()'].join(', ')}
FROM "d_${t}" d;`);
  if (fixSelf) w(`UPDATE "Visits" v SET "FeeWaivedAgainstVisitId" = (SELECT new FROM "m_Visits" WHERE old = d."FeeWaivedAgainstVisitId")
FROM "d_Visits" d WHERE v."Id" = (SELECT new FROM "m_Visits" WHERE old = d."Id") AND d."FeeWaivedAgainstVisitId" IS NOT NULL;`);
}

w(`
-- ── Number counters: never lower than what the desktop issued ───────────────
INSERT INTO "Counters" ("Id","Name","Prefix","LastNumber","TenantId","RowVersion","CreatedAt","IsDeleted")
SELECT gen_random_uuid(), c.name, c.prefix, c.last, (SELECT id FROM _clinic), pg_temp.rv(), now()::timestamp, false
FROM d_counters c
ON CONFLICT ("TenantId","Name") DO UPDATE SET "LastNumber" = GREATEST("Counters"."LastNumber", EXCLUDED."LastNumber"), "UpdatedAt" = now()::timestamp, "RowVersion" = pg_temp.rv();

-- ── Check and report ────────────────────────────────────────────────────────
DO $$
DECLARE t uuid := (SELECT id FROM _clinic); n bigint; expected bigint; tbl text;
BEGIN
  FOREACH tbl IN ARRAY ARRAY[${reloaded.map(t => `'${t}'`).join(', ')}] LOOP
    EXECUTE format('SELECT count(*) FROM %I x WHERE x."TenantId" = $1 AND x."Id" IN (SELECT new FROM %I)', tbl, 'm_' || tbl) INTO n USING t;
    EXECUTE format('SELECT count(*) FROM %I', 'd_' || tbl) INTO expected;
    IF n <> expected THEN RAISE EXCEPTION '% has % of the desktop''s % rows online', tbl, n, expected; END IF;
  END LOOP;
END $$;
SELECT 'after' AS "when", ${reloaded.map(t => `(SELECT count(*) FROM "${t}" WHERE "TenantId" = (SELECT id FROM _clinic)) AS "${t}"`).join(', ')};
SELECT "Name", "Prefix", "LastNumber" FROM "Counters" WHERE "TenantId" = (SELECT id FROM _clinic) ORDER BY 1;
SELECT max("BillDate") AS last_bill, count(*) AS bills FROM "Sales" WHERE "TenantId" = (SELECT id FROM _clinic);

\\if :{?dryrun}
ROLLBACK;
\\echo 'DRY RUN - rolled back, nothing changed.'
\\else
COMMIT;
\\echo 'Reloaded.'
\\endif
`);

writeFileSync(outPath, out.join('\n') + '\n', 'utf8'); // no BOM
console.log(`wrote ${outPath}`);
console.log(order.map(t => `${t} ${counts[t]}`).join(', '));
console.log('counters', counters.map(c => `${c.Name}=${c.Prefix}${c.LastNumber}`).join(' '));
