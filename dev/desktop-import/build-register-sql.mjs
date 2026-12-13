// Builds register-<clinic>.sql: onboards a clinic's hand-kept patient register (an Excel sheet of
// date, name, age, phone - written before the software) as patients. Patients only: the register
// has no doctor, fee or diagnosis, so no visit is invented.
//
// Usage:  node dev/desktop-import/build-register-sql.mjs <register.xlsx> <out.sql> <report.csv>
// Then:   psql ... -v clinic=<code> -v dryrun=1 -f <out.sql>    (rehearse)
//         psql ... -v clinic=<code> -f <out.sql>                (for real; after the reload, if any)
//
// Rules (README.md):
//   - One patient per phone + name. The same child on many dates becomes one patient; brothers
//     and sisters sharing a parent's phone stay separate patients.
//   - Skipped when the clinic already has a patient with the same phone (last 10 digits) and name
//     (letters only, any case) - so it can be run again safely, and it never doubles the desktop's.
//   - Age is the one written on the child's latest visit, carried forward to today.
//   - The register has no sex: every patient gets the -v gender=... value (1 male, 2 female,
//     3 other; default 3), to be corrected at the next visit.
//   - Patient numbers continue the clinic's own counter.
import { readFileSync, writeFileSync, mkdtempSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [xlsx, outPath, reportPath] = process.argv.slice(2);
if (!xlsx || !outPath || !reportPath) { console.error('usage: build-register-sql.mjs <register.xlsx> <out.sql> <report.csv>'); process.exit(2); }

// ── read the first sheet (an .xlsx is a zip of XML; Windows tar reads zips) ──
const dir = mkdtempSync(join(tmpdir(), 'register-'));
execFileSync(process.platform === 'win32' ? 'C:\\Windows\\System32\\tar.exe' : 'tar', ['-xf', xlsx, '-C', dir]);
const decode = s => s.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&#(\d+);/g, (_, n) => String.fromCharCode(+n)).replace(/&amp;/g, '&');
let shared = [];
try {
  shared = (readFileSync(join(dir, 'xl', 'sharedStrings.xml'), 'utf8').match(/<si>[\s\S]*?<\/si>/g) ?? [])
    .map(si => decode((si.match(/<t[^>]*>([\s\S]*?)<\/t>/g) ?? []).map(t => t.replace(/<[^>]+>/g, '')).join('')));
} catch { /* no shared strings */ }
const colIndex = ref => [...ref.match(/^[A-Z]+/)[0]].reduce((n, c) => n * 26 + c.charCodeAt(0) - 64, 0) - 1;
const sheet = readFileSync(join(dir, 'xl', 'worksheets', 'sheet1.xml'), 'utf8');
const grid = (sheet.match(/<row[^>]*>[\s\S]*?<\/row>/g) ?? []).map(row => {
  const cells = [];
  for (const c of row.match(/<c [^>]*?(\/>|>[\s\S]*?<\/c>)/g) ?? []) {
    const t = (c.match(/ t="(\w+)"/) ?? [])[1];
    let v = (c.match(/<v>([\s\S]*?)<\/v>/) ?? [])[1];
    if (t === 's') v = shared[+v]; else if (t === 'inlineStr') v = decode((c.match(/<t[^>]*>([\s\S]*?)<\/t>/) ?? [])[1] ?? ''); else if (v !== undefined) v = decode(v);
    cells[colIndex(c.match(/r="([A-Z]+\d+)"/)[1])] = v ?? null;
  }
  return Array.from(cells, x => x ?? null);
});

// Columns by header: date, name, age, phone (spelling in the sheet varies).
const header = grid[0].map(h => String(h ?? '').toLowerCase());
const col = re => header.findIndex(h => re.test(h));
const iDate = col(/date/), iName = col(/name/), iAge = col(/age/), iPhone = col(/ph|mob|numb/);
if ([iDate, iName, iAge, iPhone].some(i => i < 0)) { console.error('Expected columns date, name, age, phone; found', grid[0]); process.exit(1); }

const today = new Date();
const isoDay = d => d.toISOString().slice(0, 10);
const parseDate = v => {
  if (v === null || v === undefined || v === '') return null;
  let d = null;
  if (/^\d+(\.\d+)?$/.test(String(v))) d = new Date(Date.UTC(1899, 11, 30) + Number(v) * 86400000); // Excel serial
  else { const m = String(v).trim().match(/^(\d{1,2})[/.-](\d{1,2})[/.-](\d{2,4})$/); if (m) d = new Date(Date.UTC(m[3].length === 2 ? 2000 + +m[3] : +m[3], +m[2] - 1, +m[1])); }
  // A year the clinic could not have written (the software era is 2025 on; 2005 is a slip of the pen).
  if (!d || isNaN(d) || d.getUTCFullYear() < 2024 || d > today) return null;
  return d;
};
// "4 years 6 months", "25 months", "2 yersa", "10 dadys", "1 months 2 dya", "3 weeks"
const parseAge = v => {
  const s = String(v ?? '').toLowerCase();
  let months = 0, found = false;
  for (const [, n, unit] of s.matchAll(/(\d+)\s*([a-z]*)/g)) {
    found = true;
    const u = unit[0];
    if (u === 'y') months += 12 * +n;
    else if (u === 'm') months += +n;
    else if (u === 'w') months += Math.floor(+n / 4.345);
    else if (u === 'd') months += Math.floor(+n / 30.44);
    else if (!unit) months += 12 * +n; // a bare number is years
    else found = false;
  }
  return found ? months : null;
};
const digits = s => String(s ?? '').replace(/\D/g, '');
const cleanPhone = p => { let d = digits(p); if (d.length === 11 && d.startsWith('0')) d = d.slice(1); if (d.length === 12 && d.startsWith('91')) d = d.slice(2); return d; };
const cleanName = s => String(s ?? '').trim().replace(/\s+/g, ' ');
const nameKey = s => cleanName(s).toLowerCase().replace(/[^a-z]/g, '');

// ── group the visits into people ────────────────────────────────────────────
const report = [['row', 'date', 'name', 'age', 'phone', 'note']];
const people = new Map();
grid.slice(1).forEach((r, i) => {
  const rowNo = i + 2;
  const name = cleanName(r[iName]);
  if (!name) { report.push([rowNo, r[iDate], r[iName], r[iAge], r[iPhone], 'skipped: no name']); return; }
  const phone = cleanPhone(r[iPhone]);
  const date = parseDate(r[iDate]);
  const months = parseAge(r[iAge]);
  const notes = [];
  if (phone.length !== 10) notes.push(`phone has ${phone.length} digits - imported as written`);
  if (!date) notes.push(`date "${r[iDate]}" not usable - age not carried forward`);
  if (months === null) notes.push(`age "${r[iAge]}" not understood - age left 0`);
  if (notes.length) report.push([rowNo, date ? isoDay(date) : r[iDate], name, r[iAge], r[iPhone], notes.join('; ')]);
  const key = `${phone}|${nameKey(name)}`;
  const p = people.get(key) ?? { name, phone, first: null, last: null, ageMonths: null, ageAt: null, rows: [] };
  p.rows.push(rowNo);
  if (date && (!p.first || date < p.first)) p.first = date;
  if (months !== null && (!p.ageAt || (date && date >= p.ageAt))) { p.ageMonths = months; p.ageAt = date; }
  if (date && (!p.last || date > p.last)) p.last = date;
  people.set(key, p);
});
for (const p of people.values()) if (p.rows.length > 1) report.push([p.rows.join(' '), '', p.name, '', p.phone, `one patient from ${p.rows.length} rows`]);

// ── SQL ────────────────────────────────────────────────────────────────────
const q = v => v === null || v === undefined ? 'NULL' : `'${String(v).replace(/'/g, "''")}'`;
const list = [...people.values()].sort((a, b) => (a.first ?? today) - (b.first ?? today) || a.name.localeCompare(b.name));
const out = [];
const w = s => out.push(s);
w(`-- Onboard a hand-kept patient register as patients (no visits).`);
w(`-- Generated ${new Date().toISOString().slice(0, 19)} from ${xlsx.split(/[\\/]/).pop()} by dev/desktop-import/build-register-sql.mjs.`);
w(`-- ${grid.length - 1} register rows -> ${list.length} distinct patients (phone + name).`);
w(`--`);
w(`-- Rehearse:  psql ... -v clinic=<code> -v dryrun=1 -f this.sql`);
w(`-- For real:  psql ... -v clinic=<code> [-v gender=1|2|3] -f this.sql     (run after any reload)`);
w(`\\set ON_ERROR_STOP on`);
w(`\\if :{?clinic}\n\\else\n\\echo 'Give the clinic code: -v clinic=<code>'\n\\quit\n\\endif`);
w(`\\if :{?gender}\n\\else\n\\set gender 3\n\\endif`);
w(`BEGIN;`);
w(`CREATE TEMP TABLE _clinic ON COMMIT DROP AS SELECT "Id" AS id, "ClinicName" AS name FROM "Tenants" WHERE lower("Slug") = lower(:'clinic');`);
w(`DO $$ BEGIN
  IF (SELECT count(*) FROM _clinic) <> 1 THEN RAISE EXCEPTION 'No clinic has the code given in -v clinic=...'; END IF;
  RAISE NOTICE 'Clinic: %', (SELECT name FROM _clinic);
END $$;`);
w(`CREATE TEMP TABLE _reg (seq int, name text, phone text, age_months int, age_on date, first_seen date) ON COMMIT DROP;`);
for (let i = 0; i < list.length; i += 300) {
  w(`INSERT INTO _reg VALUES\n${list.slice(i, i + 300).map((p, j) => `(${i + j + 1},${q(p.name)},${q(p.phone)},${p.ageMonths ?? 'NULL'},${p.ageAt ? q(isoDay(p.ageAt)) : 'NULL'},${p.first ? q(isoDay(p.first)) : 'NULL'})`).join(',\n')};`);
}
w(`
-- Already a patient of this clinic (same last 10 digits of the phone, same name letters)?
CREATE TEMP TABLE _new ON COMMIT DROP AS
SELECT r.* FROM _reg r
WHERE NOT EXISTS (
  SELECT 1 FROM "Patients" p
  WHERE p."TenantId" = (SELECT id FROM _clinic) AND NOT p."IsDeleted"
    AND right(regexp_replace(p."Phone", '[^0-9]', '', 'g'), 10) = right(r.phone, 10)
    AND regexp_replace(lower(p."Name"), '[^a-z]', '', 'g') = regexp_replace(lower(r.name), '[^a-z]', '', 'g'));
SELECT (SELECT count(*) FROM _reg) AS register_patients, (SELECT count(*) FROM _new) AS to_add, (SELECT count(*) FROM _reg) - (SELECT count(*) FROM _new) AS already_there;

-- Patient numbers from the clinic's own counter, held while this runs.
INSERT INTO "Counters" ("Id","Name","Prefix","LastNumber","TenantId","RowVersion","CreatedAt","IsDeleted")
SELECT gen_random_uuid(), 'Patient', 'P', 0, (SELECT id FROM _clinic), decode(replace(gen_random_uuid()::text,'-',''),'hex'), now()::timestamp, false
ON CONFLICT ("TenantId","Name") DO NOTHING;
DO $$ BEGIN PERFORM 1 FROM "Counters" WHERE "TenantId" = (SELECT id FROM _clinic) AND "Name" = 'Patient' FOR UPDATE; END $$;
CREATE TEMP TABLE _ctr ON COMMIT DROP AS
SELECT "Prefix" AS prefix, "LastNumber" AS last FROM "Counters" WHERE "TenantId" = (SELECT id FROM _clinic) AND "Name" = 'Patient';

INSERT INTO "Patients" ("Id","PatientNo","Name","Phone","Gender","Age","AgeMonths","TenantId","RowVersion","CreatedAt","IsDeleted")
SELECT gen_random_uuid(),
       (SELECT prefix FROM _ctr) || lpad(((SELECT last FROM _ctr) + row_number() OVER (ORDER BY n.seq))::text, 5, '0'),
       n.name, n.phone, :gender,
       a.total / 12, a.total % 12,
       (SELECT id FROM _clinic), decode(replace(gen_random_uuid()::text,'-',''),'hex'),
       COALESCE(n.first_seen::timestamp + time '09:00', now()::timestamp), false
FROM _new n
CROSS JOIN LATERAL (
  SELECT COALESCE(n.age_months, 0)
       + CASE WHEN n.age_on IS NULL THEN 0
              ELSE (extract(year FROM age(current_date, n.age_on)) * 12 + extract(month FROM age(current_date, n.age_on)))::int END AS total
) a;

UPDATE "Counters" SET "LastNumber" = "LastNumber" + (SELECT count(*) FROM _new), "UpdatedAt" = now()::timestamp,
       "RowVersion" = decode(replace(gen_random_uuid()::text,'-',''),'hex')
WHERE "TenantId" = (SELECT id FROM _clinic) AND "Name" = 'Patient';

SELECT min("PatientNo") AS first_no, max("PatientNo") AS last_no, count(*) AS added
FROM "Patients" WHERE "TenantId" = (SELECT id FROM _clinic) AND "PatientNo" > (SELECT prefix || lpad(last::text, 5, '0') FROM _ctr);

\\if :{?dryrun}
ROLLBACK;
\\echo 'DRY RUN - rolled back, nothing changed.'
\\else
COMMIT;
\\echo 'Register patients added.'
\\endif
`);
writeFileSync(outPath, out.join('\n') + '\n', 'utf8');
writeFileSync(reportPath, report.map(r => r.map(c => `"${String(c ?? '').replace(/"/g, '""')}"`).join(',')).join('\r\n') + '\r\n', 'utf8');
console.log(`wrote ${outPath} (${list.length} patients from ${grid.length - 1} rows) and ${reportPath} (${report.length - 1} notes)`);
