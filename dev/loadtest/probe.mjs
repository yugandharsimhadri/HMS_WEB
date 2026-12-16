// Load test for dev\Run-LoadTest.ps1. Two steps:
//   node probe.mjs register <baseUrl> <clinics>   - signs up the clinics lt01..ltNN
//   node probe.mjs run <baseUrl> <clinics> <users> <seconds> <p95LimitMs>
// The clinics' admin password comes from LOADTEST_PASSWORD (made up per run by the
// script, never written down). Exit code 1 when any request fails or a screen's p95
// is over the limit.
const [, , step, base, clinicsArg, usersArg = '100', secondsArg = '30', limitArg = '800'] = process.argv;
const clinics = Number(clinicsArg);
const password = process.env.LOADTEST_PASSWORD;
if (!password) { console.error('LOADTEST_PASSWORD is not set'); process.exit(2); }
const code = (i) => `lt${String(i).padStart(2, '0')}`;

async function post(path, body, token) {
  const r = await fetch(base + path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: JSON.stringify(body),
  });
  const text = await r.text();
  if (!r.ok) throw new Error(`${path} -> ${r.status}: ${text.slice(0, 200)}`);
  return text ? JSON.parse(text) : null;
}

if (step === 'register') {
  for (let i = 1; i <= clinics; i++) {
    await post('/api/tenants/register', {
      clinicName: `Load Test Clinic ${i}`, clinicCode: code(i), username: 'admin',
      password, phone: `98${String(10000000 + i).slice(-8)}`,
    });
  }
  console.log(`registered ${clinics} clinics`);
  process.exit(0);
}

if (step !== 'run') { console.error(`unknown step ${step}`); process.exit(2); }

// ── Sign in to every clinic ─────────────────────────────────────────────
const tokens = [];
for (let i = 1; i <= clinics; i++) {
  const r = await post('/api/auth/login', { username: `admin@${code(i)}`, password });
  tokens.push(r.token);
}

const local = (d) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
const today = new Date();
const monthAgo = new Date(today.getTime() - 30 * 86400000);
const words = ['ravi', 'lakshmi', 'priya', 'kumar', 'reddy', 'sharma', 'anika 12', 'srinu'];
const medicines = ['para', 'amox', 'cetir', 'panto', 'metf', 'azith', 'ibup', 'dolo'];
const pick = (xs) => xs[Math.floor(Math.random() * xs.length)];
const phone = () => String(9000000000 + Math.floor(Math.random() * 999999999)).slice(0, 7 + Math.floor(Math.random() * 4));

// What a clinic does all day, weighted: the queue and searches most, reports least.
const screens = [
  // The day's tokens and the pharmacy bills raised against them, in one answer.
  ['OPD queue', 30, () => `/api/visits/day?date=${local(today)}`],
  ['patient search (name)', 20, () => `/api/patients/lookup?term=${encodeURIComponent(pick(words))}&take=20`],
  ['patient search (phone)', 10, () => `/api/patients/lookup?term=${phone()}&take=20`],
  ['patients page', 4, () => '/api/patients?term=&take=200'],
  ['patient record', 8, (c) => `/api/patients/${pick(c.patients)}/record`],
  ['pharmacy counter', 8, () => '/api/pharmacy/counter'],
  ['signing in', 5, () => '/api/app/start'],
  ['medicine search', 15, () => `/api/pharmacy/products?term=${pick(medicines)}`],
  ['settings', 10, () => '/api/settings/general'],
  // The waiting-room television, which asks every five seconds from the moment
  // reception opens it until they close up - the one screen nobody ever walks
  // away from. A clinic may have more than one of them.
  ['waiting-room board', 12, () => '/api/display/board'],
  ['dashboard', 8, () => '/api/dashboard'],
  ['day book (month)', 4, () => `/api/reports/DayBook?from=${local(monthAgo)}&to=${local(today)}`],
  ['collections (month)', 3, () => `/api/reports/collections/summary?from=${local(monthAgo)}&to=${local(today)}`],
];
const weightTotal = screens.reduce((s, x) => s + x[1], 0);
function choose() {
  let r = Math.random() * weightTotal;
  for (const s of screens) { if ((r -= s[1]) < 0) return s; }
  return screens[0];
}

// Somebody's record has to be asked for by id: a hundred of each clinic's patients.
const clinicsAsked = await Promise.all(tokens.map(async (token) => {
  const r = await fetch(base + '/api/patients?term=&take=100', { headers: { Authorization: `Bearer ${token}` } });
  return { token, patients: (await r.json()).map((p) => p.id) };
}));

// Warm up: every screen once for every clinic, not timed. A server that has been up a
// while has compiled its code and filled its caches; the first minute after a start is
// not what a clinic sees all day.
for (const clinic of clinicsAsked) {
  await Promise.all(screens.map(([, , path]) =>
    fetch(base + path(clinic), { headers: { Authorization: `Bearer ${clinic.token}` } }).then((r) => r.arrayBuffer()).catch(() => null)));
}

const results = new Map(screens.map(([name]) => [name, { ms: [], errors: 0, sample: '' }]));
const users = Number(usersArg);
const until = Date.now() + Number(secondsArg) * 1000;

async function user(u) {
  const clinic = clinicsAsked[u % clinicsAsked.length]; // users spread over the clinics
  while (Date.now() < until) {
    const [name, , path] = choose();
    const r = results.get(name);
    const t = performance.now();
    try {
      const res = await fetch(base + path(clinic), { headers: { Authorization: `Bearer ${clinic.token}` } });
      await res.arrayBuffer();
      if (!res.ok) { r.errors++; r.sample ||= `HTTP ${res.status}`; }
    } catch (e) { r.errors++; r.sample ||= String(e.message ?? e); }
    r.ms.push(performance.now() - t);
    await new Promise((ok) => setTimeout(ok, 200 + Math.random() * 600)); // a person, not a loop
  }
}

const started = Date.now();
await Promise.all(Array.from({ length: users }, (_, u) => user(u)));
const elapsed = (Date.now() - started) / 1000;

const limit = Number(limitArg);
let failed = false;
let total = 0;
console.log(`\n${users} users over ${clinics} clinics for ${elapsed.toFixed(0)} s\n`);
console.log('screen                    requests   p50    p95    max  errors');
for (const [name, r] of results) {
  const xs = r.ms.sort((a, b) => a - b);
  total += xs.length;
  if (xs.length === 0) continue;
  const q = (f) => xs[Math.min(xs.length - 1, Math.floor(f * xs.length))];
  const bad = r.errors > 0 || q(0.95) > limit;
  failed ||= bad;
  console.log(`${name.padEnd(25)} ${String(xs.length).padStart(8)} ${q(0.5).toFixed(0).padStart(5)} ${q(0.95).toFixed(0).padStart(6)} ${xs.at(-1).toFixed(0).padStart(6)} ${String(r.errors).padStart(7)}${bad ? '  <-- over the limit' : ''}${r.sample ? '  ' + r.sample : ''}`);
}
console.log(`\n${total} requests, ${(total / elapsed).toFixed(0)} a second. Limit: p95 ${limit} ms and no errors.`);
console.log(failed ? 'LOAD TEST FAILED' : 'LOAD TEST PASSED');
process.exit(failed ? 1 : 0);
