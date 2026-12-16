import { useCallback, useState, type FormEvent, type ReactNode } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type {
  AntenatalVisitView, Gender, GynecChart, GynecProfile, PatientLookup, PregnancyOutcome, PregnancyView,
} from '../api/types';
import { LabResultsPanel } from '../clinical/LabResults';
import { useSeesLabResults } from '../clinical/useSeesLabResults';
import { useCarriedPatient } from '../shell/carriedPatient';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { PatientPicker } from '../shell/PatientPicker';
import { usePatientSearch } from '../shell/usePatientSearch';
import { ClearAndCancel } from '../shell/ClearAndCancel';

/**
 * Gynecology and antenatal care, for every login. The confidential details -
 * abortions, contraception, past history and notes, risk notes, visit notes, a
 * miscarriage or "other" outcome - are for doctors (Doctor and Admin logins):
 * for anyone else the server leaves them out (chart.restricted) and ignores
 * them on save, and this screen does not offer the fields. Every detail is optional - the
 * doctor records what the patient chooses to share. There is no field for the
 * sex of a foetus anywhere (PCPNDT); the baby's sex is recorded only at birth.
 */

type Act = (path: string, body?: unknown, done?: string) => Promise<boolean>;

const localToday = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};
const show = (iso: string | null | undefined) =>
  iso ? new Date(iso).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }) : '-';
const dateOnly = (iso: string | null | undefined) => (iso ? iso.slice(0, 10) : '');
const num = (s: string) => (s.trim() === '' ? null : Number(s));
const text = (s: string) => (s.trim() === '' ? null : s.trim());
const str = (n: number | null | undefined) => (n === null || n === undefined ? '' : String(n));
/** Yes / No / not said, for the questions a patient may leave unanswered. */
const tri = (s: string) => (s === 'yes' ? true : s === 'no' ? false : null);
const triOf = (b: boolean | null | undefined) => (b === true ? 'yes' : b === false ? 'no' : '');

const OUTCOMES: { value: PregnancyOutcome; label: string; birth: boolean }[] = [
  { value: 'NormalDelivery', label: 'Normal delivery', birth: true },
  { value: 'Caesarean', label: 'Caesarean', birth: true },
  { value: 'AssistedDelivery', label: 'Assisted delivery', birth: true },
  { value: 'Miscarriage', label: 'Miscarriage', birth: false },
  { value: 'Other', label: 'Other', birth: false },
];
/** Null when the server left a confidential outcome out: the pregnancy just shows as ended. */
const outcomeLabel = (o: PregnancyOutcome | null) => OUTCOMES.find((x) => x.value === o)?.label ?? 'Ended';

export function GynecologyPage() {
  const [chart, setChart] = useState<GynecChart | null>(null);
  const [version, setVersion] = useState(0);
  const [addingPatient, setAddingPatient] = useState(false);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async (patientId: string) => {
    setError(null);
    setStatus('');
    try {
      setChart(await api.get<GynecChart>(`/api/gynecology/patients/${patientId}`));
      setVersion((v) => v + 1);
    } catch (err) {
      setChart(null);
      setError(err instanceof ApiError ? err.message : 'Could not open the record.');
    }
  }, []);

  const { search, setSearch, matches, reset: resetSearch } = usePatientSearch({
    onSingleMatch: (p: PatientLookup) => void load(p.id),
  });
  useCarriedPatient(chart?.patientId ?? null, (p) => void load(p.id));

  const seesLab = useSeesLabResults();
  /** Whose lab results are open: asked for, not read with every chart. */
  const [labFor, setLabFor] = useState<string | null>(null);

  /** Every change answers with the chart as it now stands. */
  const act: Act = useCallback(async (path, body, done) => {
    setError(null);
    setBusy(true);
    try {
      setChart(await api.post<GynecChart>(path, body ?? {}));
      setVersion((v) => v + 1);
      setStatus(done ?? 'Saved.');
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not save.');
      return false;
    } finally {
      setBusy(false);
    }
  }, []);

  const ongoing = chart?.pregnancies.find((p) => p.status === 'Ongoing') ?? null;
  const past = chart?.pregnancies.filter((p) => p.status === 'Ended') ?? [];

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Gynecology</h1>
          <p className="hint">
            Every detail is optional.{chart?.restricted
              ? ' Some details are seen by doctors only and are not shown here.'
              : ' Abortions, contraception, history, notes and miscarriages are seen by doctors only.'}
          </p>
        </div>
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      <section className="card">
        <h2>Patient</h2>
        {chart ? (
          <div className="counter-selected">
            <strong>{chart.patientName}</strong>
            <span className="hint"> · {chart.patientNo} · {chart.ageText}{chart.gender !== 'Female' ? ` · registered as ${chart.gender}` : ''}</span>
            <button type="button" className="ghost" onClick={() => { setChart(null); setStatus(''); resetSearch(); }}>Change patient</button>
          </div>
        ) : (
          <PatientPicker
            enterTakesFirst
            group="Gynecology"
            search={search}
            onSearchChange={setSearch}
            matches={matches}
            onPick={(p) => { void load(p.id); resetSearch(); }}
            onNewPatient={() => setAddingPatient(true)}
          />
        )}
      </section>

      {chart && (
        <>
          <ProfileCard key={`profile-${version}`} chart={chart} act={act} busy={busy} />
          {ongoing
            ? <PregnancyCard key={`preg-${version}`} pregnancy={ongoing} act={act} busy={busy} restricted={chart.restricted} />
            : <StartPregnancyCard key={`start-${version}`} patientId={chart.patientId} act={act} busy={busy} restricted={chart.restricted} />}
          {past.length > 0 && <PastPregnancies pregnancies={past} act={act} busy={busy} hasOngoing={!!ongoing} restricted={chart.restricted} />}
          {seesLab && (labFor === chart.patientId
            ? <LabResultsPanel key={chart.patientId} patientId={chart.patientId} />
            : <p><button type="button" className="ghost" onClick={() => setLabFor(chart.patientId)}>Show lab results</button></p>)}
        </>
      )}

      {addingPatient && (
        <PatientEditorDialog
          existing={null}
          onClose={() => setAddingPatient(false)}
          onSaved={(_message, saved) => {
            setAddingPatient(false);
            resetSearch();
            if (saved) void load(saved.id);
          }}
        />
      )}
    </div>
  );
}

// ── Background ─────────────────────────────────────────────────────────────

function ProfileCard({ chart, act, busy }: { chart: GynecChart; act: Act; busy: boolean }) {
  const p: Partial<GynecProfile> = chart.profile ?? {};
  const [open, setOpen] = useState(!chart.profile);
  const [f, setF] = useState({
    gravida: str(p.gravida), para: str(p.para), living: str(p.living), abortions: str(p.abortions),
    previousCaesareans: str(p.previousCaesareans), menarcheAge: str(p.menarcheAge), cycleLengthDays: str(p.cycleLengthDays),
    cycleRegular: triOf(p.cycleRegular), rhNegative: triOf(p.rhNegative),
    contraception: p.contraception ?? '', pastHistory: p.pastHistory ?? '', notes: p.notes ?? '',
  });
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });

  const save = (e: FormEvent) => {
    e.preventDefault();
    void act(`/api/gynecology/patients/${chart.patientId}/profile`, {
      gravida: num(f.gravida), para: num(f.para), living: num(f.living), abortions: num(f.abortions),
      previousCaesareans: num(f.previousCaesareans), menarcheAge: num(f.menarcheAge), cycleLengthDays: num(f.cycleLengthDays),
      cycleRegular: tri(f.cycleRegular), rhNegative: tri(f.rhNegative),
      contraception: text(f.contraception), pastHistory: text(f.pastHistory), notes: text(f.notes),
    }, 'Background saved.');
  };

  const hidden = chart.restricted;
  const summary = chart.profile
    ? [`G${str(p.gravida) || '-'} P${str(p.para) || '-'} L${str(p.living) || '-'}${hidden ? '' : ` A${str(p.abortions) || '-'}`}`,
      p.previousCaesareans ? `${p.previousCaesareans} previous caesarean(s)` : '',
      p.rhNegative === true ? 'Rh negative' : p.rhNegative === false ? 'Rh positive' : ''].filter(Boolean).join(' · ')
    : 'Nothing recorded yet.';

  return (
    <section className="card">
      <h2>
        Background <span className="hint">· {summary}</span>
        <button type="button" className="ghost" onClick={() => setOpen(!open)}>{open ? 'Hide' : 'Edit'}</button>
      </h2>
      {open && (
        <form onSubmit={save}>
          <div className="gyn-grid">
            <Field label="Gravida (times pregnant)"><input type="number" min={0} value={f.gravida} onChange={set('gravida')} /></Field>
            <Field label="Para (births)"><input type="number" min={0} value={f.para} onChange={set('para')} /></Field>
            <Field label="Living children"><input type="number" min={0} value={f.living} onChange={set('living')} /></Field>
            {!hidden && <Field label="Abortions / miscarriages (doctor only)"><input type="number" min={0} value={f.abortions} onChange={set('abortions')} /></Field>}
            <Field label="Previous caesareans"><input type="number" min={0} value={f.previousCaesareans} onChange={set('previousCaesareans')} /></Field>
            <Field label="Age at first period"><input type="number" min={0} value={f.menarcheAge} onChange={set('menarcheAge')} /></Field>
            <Field label="Cycle length (days)"><input type="number" min={0} value={f.cycleLengthDays} onChange={set('cycleLengthDays')} /></Field>
            <Field label="Cycles regular">
              <select value={f.cycleRegular} onChange={set('cycleRegular')}>
                <option value="">Not recorded</option><option value="yes">Regular</option><option value="no">Irregular</option>
              </select>
            </Field>
            <Field label="Rh">
              <select value={f.rhNegative} onChange={set('rhNegative')}>
                <option value="">Not recorded</option><option value="no">Positive</option><option value="yes">Negative</option>
              </select>
            </Field>
            {!hidden && (
              <>
                <Field label="Contraception (doctor only)"><input value={f.contraception} onChange={set('contraception')} /></Field>
                <Field label="Past history (doctor only)" wide><input value={f.pastHistory} onChange={set('pastHistory')} placeholder="Surgeries, conditions" /></Field>
                <Field label="Notes (doctor only)" wide><input value={f.notes} onChange={set('notes')} /></Field>
              </>
            )}
          </div>
          <div className="settings-actions"><button type="submit" className="primary" disabled={busy}>Save background</button></div>
        </form>
      )}
    </section>
  );
}

// ── Pregnancy ──────────────────────────────────────────────────────────────

function StartPregnancyCard({ patientId, act, busy, restricted }: { patientId: string; act: Act; busy: boolean; restricted: boolean }) {
  const [lmp, setLmp] = useState('');
  const [scanEdd, setScanEdd] = useState('');
  const [riskNotes, setRiskNotes] = useState('');
  return (
    <section className="card">
      <h2>Pregnancy</h2>
      <p className="hint">No ongoing pregnancy. Dates are optional; with the LMP or a scan due date the weeks and checklist are worked out.</p>
      <form onSubmit={(e) => {
        e.preventDefault();
        void act(`/api/gynecology/patients/${patientId}/pregnancies`,
          { lmp: lmp || null, scanEdd: scanEdd || null, riskNotes: text(riskNotes) }, 'Pregnancy started.');
      }}>
        <div className="gyn-grid">
          <Field label="LMP (first day)"><input type="date" value={lmp} max={localToday()} onChange={(e) => setLmp(e.target.value)} /></Field>
          <Field label="Due date by scan"><input type="date" value={scanEdd} onChange={(e) => setScanEdd(e.target.value)} /></Field>
          {!restricted && <Field label="Risk notes (doctor only)" wide><input value={riskNotes} onChange={(e) => setRiskNotes(e.target.value)} placeholder="Optional" /></Field>}
        </div>
        <div className="settings-actions"><button type="submit" className="primary" disabled={busy}>Start pregnancy</button></div>
      </form>
    </section>
  );
}

function PregnancyCard({ pregnancy: p, act, busy, restricted }: { pregnancy: PregnancyView; act: Act; busy: boolean; restricted: boolean }) {
  const [editingDates, setEditingDates] = useState(false);
  const [lmp, setLmp] = useState(dateOnly(p.lmp));
  const [scanEdd, setScanEdd] = useState(dateOnly(p.scanEdd));
  const [riskNotes, setRiskNotes] = useState(p.riskNotes ?? '');
  const [editingVisit, setEditingVisit] = useState<AntenatalVisitView | null>(null);
  const [addingVisit, setAddingVisit] = useState(false);
  const [recordingOutcome, setRecordingOutcome] = useState(false);

  const weeks = p.gestationalWeeks !== null ? `${p.gestationalWeeks}w ${p.gestationalDays}d` : '-';

  return (
    <section className="card">
      <h2>
        Pregnancy
        <span className="hint"> · started {show(p.createdAt)}</span>
        <button type="button" className="ghost" onClick={() => void openPdf(`/api/gynecology/pregnancies/${p.id}/card`)}>Print antenatal card</button>
      </h2>

      <div className="gyn-summary">
        <div><span className="hint">Due date</span><strong>{show(p.edd)}</strong>{p.scanEdd && <span className="hint">by scan</span>}</div>
        <div><span className="hint">Weeks today</span><strong>{weeks}</strong>{p.trimester && <span className="hint">trimester {p.trimester}</span>}</div>
        <div><span className="hint">LMP</span><strong>{show(p.lmp)}</strong></div>
        <div><span className="hint">Next visit</span><strong>{show(p.nextVisitOn)}</strong></div>
      </div>

      {(p.riskFlags.length > 0 || p.riskNotes) && (
        <p className="gyn-risks">
          {p.riskFlags.map((r) => <span key={r} className="badge unpaid">{r}</span>)}
          {p.riskNotes && <span className="badge">{p.riskNotes}</span>}
        </p>
      )}

      {editingDates ? (
        <form onSubmit={async (e) => {
          e.preventDefault();
          if (await act(`/api/gynecology/pregnancies/${p.id}`, { lmp: lmp || null, scanEdd: scanEdd || null, riskNotes: text(riskNotes) }, 'Pregnancy updated.'))
            setEditingDates(false);
        }}>
          <div className="gyn-grid">
            <Field label="LMP (first day)"><input type="date" value={lmp} max={localToday()} onChange={(e) => setLmp(e.target.value)} /></Field>
            <Field label="Due date by scan"><input type="date" value={scanEdd} onChange={(e) => setScanEdd(e.target.value)} /></Field>
            {!restricted && <Field label="Risk notes (doctor only)" wide><input value={riskNotes} onChange={(e) => setRiskNotes(e.target.value)} /></Field>}
          </div>
          <div className="settings-actions">
            <button type="submit" className="primary" disabled={busy}>Save</button>
            <button type="button" className="ghost" onClick={() => setEditingDates(false)}>Cancel</button>
          </div>
        </form>
      ) : (
        <div className="inline-form">
          <button type="button" className="ghost" onClick={() => setEditingDates(true)}>{restricted ? 'Edit dates' : 'Edit dates and risk notes'}</button>
        </div>
      )}

      <h3>Checklist</h3>
      <table>
        <thead><tr><th></th><th>Item</th><th>Weeks</th><th>Due</th><th>Status</th></tr></thead>
        <tbody>
          {p.milestones.map((m) => (
            <tr key={m.key}>
              <td>
                <input type="checkbox" checked={m.done} disabled={busy} aria-label={m.label}
                       onChange={() => void act(`/api/gynecology/pregnancies/${p.id}/milestones`, { key: m.key, done: !m.done }, m.done ? `${m.label}: not done.` : `${m.label}: done.`)} />
              </td>
              <td>{m.label}</td>
              <td>{m.fromWeek}-{m.toWeek}</td>
              <td>{m.from ? `${show(m.from)} - ${show(m.to)}` : '-'}</td>
              <td><span className={`badge gyn-${m.state}`}>{m.state === 'done' ? 'Done' : m.state === 'due' ? 'Due now' : m.state === 'overdue' ? 'Overdue' : 'Upcoming'}</span></td>
            </tr>
          ))}
        </tbody>
      </table>

      <h3>
        Visits
        {!addingVisit && !editingVisit && <button type="button" onClick={() => setAddingVisit(true)}>+ Add visit</button>}
      </h3>
      {(addingVisit || editingVisit) && (
        <VisitForm
          pregnancyId={p.id}
          visit={editingVisit}
          act={act}
          busy={busy}
          restricted={restricted}
          onDone={() => { setAddingVisit(false); setEditingVisit(null); }}
        />
      )}
      <table>
        <thead><tr><th>Date</th><th>Weeks</th><th>Weight</th><th>BP</th><th>FH</th><th>FHR</th><th>Hb</th><th>Urine alb/sugar</th><th>Next</th><th></th></tr></thead>
        <tbody>
          {p.visits.map((v) => (
            <tr key={v.id}>
              <td>{show(v.visitedOn)}{v.notes && <div className="hint">{v.notes}</div>}</td>
              <td>{v.gestationalAge ?? '-'}</td>
              <td>{v.weightKg ?? '-'}</td>
              <td>{v.bloodPressure ?? '-'}</td>
              <td>{v.fundalHeightCm ?? '-'}</td>
              <td>{v.fetalHeartRate ?? '-'}</td>
              <td>{v.hbGdl ?? '-'}</td>
              <td>{v.urineAlbumin ?? '-'} / {v.urineSugar ?? '-'}</td>
              <td>{show(v.nextVisitOn)}</td>
              <td className="row-actions">
                <button type="button" className="ghost" onClick={() => { setAddingVisit(false); setEditingVisit(v); }}>Edit</button>
                <button type="button" className="ghost" disabled={busy} onClick={() => {
                  if (window.confirm(`Remove the visit of ${show(v.visitedOn)}?`))
                    void act(`/api/gynecology/pregnancies/${p.id}/visits/${v.id}/remove`, {}, 'Visit removed.');
                }}>Remove</button>
              </td>
            </tr>
          ))}
          {p.visits.length === 0 && <tr><td colSpan={10}>No visits recorded yet.</td></tr>}
        </tbody>
      </table>

      <h3>Outcome</h3>
      {recordingOutcome
        ? <OutcomeForm pregnancyId={p.id} act={act} busy={busy} restricted={restricted} onCancel={() => setRecordingOutcome(false)} />
        : (
          <div className="inline-form">
            <button type="button" onClick={() => setRecordingOutcome(true)}>Record outcome</button>
            <button type="button" className="danger" disabled={busy} onClick={() => {
              if (window.confirm('Delete this pregnancy and its visits? Only for one entered by mistake.'))
                void act(`/api/gynecology/pregnancies/${p.id}/remove`, {}, 'Pregnancy deleted.');
            }}>Delete (entered by mistake)</button>
          </div>
        )}
    </section>
  );
}

function VisitForm({ pregnancyId, visit, act, busy, restricted, onDone }: {
  pregnancyId: string; visit: AntenatalVisitView | null; act: Act; busy: boolean; restricted: boolean; onDone: () => void;
}) {
  // As the form opens: the visit being edited, or a blank one dated today. Clear goes back to it.
  const initial = () => ({
    visitedOn: visit ? dateOnly(visit.visitedOn) : localToday(),
    weightKg: str(visit?.weightKg), bloodPressure: visit?.bloodPressure ?? '', fundalHeightCm: str(visit?.fundalHeightCm),
    fetalHeartRate: str(visit?.fetalHeartRate), presentation: visit?.presentation ?? '', oedema: triOf(visit?.oedema),
    urineAlbumin: visit?.urineAlbumin ?? '', urineSugar: visit?.urineSugar ?? '', hbGdl: str(visit?.hbGdl),
    notes: visit?.notes ?? '', nextVisitOn: dateOnly(visit?.nextVisitOn),
  });
  const [f, setF] = useState(initial);
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });

  return (
    <form className="gyn-visit-form" onSubmit={async (e) => {
      e.preventDefault();
      const ok = await act(`/api/gynecology/pregnancies/${pregnancyId}/visits`, {
        id: visit?.id ?? null, visitedOn: f.visitedOn,
        weightKg: num(f.weightKg), bloodPressure: text(f.bloodPressure), fundalHeightCm: num(f.fundalHeightCm),
        fetalHeartRate: num(f.fetalHeartRate), presentation: text(f.presentation), oedema: tri(f.oedema),
        urineAlbumin: text(f.urineAlbumin), urineSugar: text(f.urineSugar), hbGdl: num(f.hbGdl),
        notes: text(f.notes), nextVisitOn: f.nextVisitOn || null,
      }, visit ? 'Visit updated.' : 'Visit added.');
      if (ok) onDone();
    }}>
      <div className="gyn-grid">
        <Field label="Date"><input type="date" required value={f.visitedOn} max={localToday()} onChange={set('visitedOn')} /></Field>
        <Field label="Weight (kg)"><input type="number" step="0.1" min={0} value={f.weightKg} onChange={set('weightKg')} /></Field>
        <Field label="BP"><input value={f.bloodPressure} onChange={set('bloodPressure')} placeholder="120/80" /></Field>
        <Field label="Fundal height (cm)"><input type="number" step="0.5" min={0} value={f.fundalHeightCm} onChange={set('fundalHeightCm')} /></Field>
        <Field label="Foetal heart rate"><input type="number" min={0} value={f.fetalHeartRate} onChange={set('fetalHeartRate')} /></Field>
        <Field label="Presentation"><input value={f.presentation} onChange={set('presentation')} placeholder="Cephalic" /></Field>
        <Field label="Oedema">
          <select value={f.oedema} onChange={set('oedema')}>
            <option value="">Not recorded</option><option value="no">No</option><option value="yes">Yes</option>
          </select>
        </Field>
        <Field label="Urine albumin"><input value={f.urineAlbumin} onChange={set('urineAlbumin')} placeholder="Nil" /></Field>
        <Field label="Urine sugar"><input value={f.urineSugar} onChange={set('urineSugar')} placeholder="Nil" /></Field>
        <Field label="Hb (g/dL)"><input type="number" step="0.1" min={0} value={f.hbGdl} onChange={set('hbGdl')} /></Field>
        <Field label="Next visit"><input type="date" value={f.nextVisitOn} min={f.visitedOn} onChange={set('nextVisitOn')} /></Field>
        {!restricted && <Field label="Notes (doctor only)" wide><input value={f.notes} onChange={set('notes')} /></Field>}
      </div>
      <div className="settings-actions">
        <button type="submit" className="primary" disabled={busy}>{visit ? 'Save visit' : 'Add visit'}</button>
        <ClearAndCancel onClear={() => setF(initial())} onCancel={onDone} busy={busy} />
      </div>
    </form>
  );
}

function OutcomeForm({ pregnancyId, act, busy, restricted, onCancel }: { pregnancyId: string; act: Act; busy: boolean; restricted: boolean; onCancel: () => void }) {
  const [outcomeOn, setOutcomeOn] = useState(localToday());
  const [outcome, setOutcome] = useState<PregnancyOutcome>('NormalDelivery');
  const [babyGender, setBabyGender] = useState<Gender | ''>('');
  const [babyWeight, setBabyWeight] = useState('');
  const [notes, setNotes] = useState('');
  const [registerBaby, setRegisterBaby] = useState(true);
  const birth = OUTCOMES.find((o) => o.value === outcome)?.birth ?? false;

  return (
    <form onSubmit={(e) => {
      e.preventDefault();
      void act(`/api/gynecology/pregnancies/${pregnancyId}/outcome`, {
        outcomeOn, outcome, babyGender: birth && babyGender ? babyGender : null,
        babyWeightKg: birth ? num(babyWeight) : null, notes: text(notes), registerBaby: birth && registerBaby,
      }, 'Outcome recorded.');
    }}>
      <div className="gyn-grid">
        <Field label="Date"><input type="date" required value={outcomeOn} max={localToday()} onChange={(e) => setOutcomeOn(e.target.value)} /></Field>
        <Field label="Outcome">
          <select value={outcome} onChange={(e) => setOutcome(e.target.value as PregnancyOutcome)}>
            {OUTCOMES.filter((o) => !restricted || o.birth).map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
          </select>
        </Field>
        {birth && (
          <>
            <Field label="Baby (sex at birth)">
              <select value={babyGender} onChange={(e) => setBabyGender(e.target.value as Gender | '')}>
                <option value="">Not recorded</option><option value="Female">Female</option><option value="Male">Male</option><option value="Other">Other</option>
              </select>
            </Field>
            <Field label="Birth weight (kg)"><input type="number" step="0.01" min={0} value={babyWeight} onChange={(e) => setBabyWeight(e.target.value)} /></Field>
          </>
        )}
        {!restricted && <Field label="Notes (doctor only)" wide><input value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>}
      </div>
      {restricted && <p className="hint">A miscarriage or other outcome is recorded by a doctor.</p>}
      {birth && (
        <label className="checkbox-label">
          <input type="checkbox" checked={registerBaby} onChange={() => setRegisterBaby(!registerBaby)} />
          <span>Register the baby as a patient <span className="hint">(&ldquo;Baby of &hellip;&rdquo;, born on this date, on the mother&apos;s number - starts the vaccine schedule in Pediatrics)</span></span>
        </label>
      )}
      <div className="settings-actions">
        <button type="submit" className="primary" disabled={busy}>Record outcome</button>
        <ClearAndCancel
          onClear={() => { setOutcomeOn(localToday()); setOutcome('NormalDelivery'); setBabyGender(''); setBabyWeight(''); setNotes(''); setRegisterBaby(true); }}
          onCancel={onCancel}
          busy={busy}
        />
      </div>
    </form>
  );
}

function PastPregnancies({ pregnancies, act, busy, hasOngoing, restricted }: { pregnancies: PregnancyView[]; act: Act; busy: boolean; hasOngoing: boolean; restricted: boolean }) {
  return (
    <section className="card">
      <h2>Earlier pregnancies</h2>
      <table className="rc-4">
        <thead><tr><th>Outcome</th><th>Date</th><th>Baby</th><th>Visits</th><th></th></tr></thead>
        <tbody>
          {pregnancies.map((p) => (
            <tr key={p.id}>
              <td>{outcomeLabel(p.outcome)}{p.outcomeNotes && <div className="hint">{p.outcomeNotes}</div>}</td>
              <td>{show(p.outcomeOn)}</td>
              <td>
                {[p.babyGender, p.babyWeightKg ? `${p.babyWeightKg} kg` : null].filter(Boolean).join(' · ') || '-'}
                {p.babyPatientNo && <div className="hint">Registered as {p.babyPatientNo}</div>}
              </td>
              <td>{p.visits.length}</td>
              <td className="row-actions">
                <button type="button" className="ghost" onClick={() => void openPdf(`/api/gynecology/pregnancies/${p.id}/card`)}>Card</button>
                {!hasOngoing && !(restricted && p.outcome === null) && (
                  <button type="button" className="ghost" disabled={busy}
                          onClick={() => void act(`/api/gynecology/pregnancies/${p.id}/reopen`, {}, 'Pregnancy reopened.')}>
                    Reopen
                  </button>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

function Field({ label, wide, children }: { label: string; wide?: boolean; children: ReactNode }) {
  return (
    <label className={wide ? 'gyn-field wide' : 'gyn-field'}>
      <span className="field-label">{label}</span>
      {children}
    </label>
  );
}
