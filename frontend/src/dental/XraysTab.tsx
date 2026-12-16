import { useCallback, useEffect, useRef, useState } from 'react';
import { useLoad } from '../shell/useLoad';
import { api, ApiError, fetchBlobUrl } from '../api/client';
import type { DentalCase, DentalToothCondition, DentalXray, DentalXrayType, PatientLookup } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { TeethField } from './ToothChart';
import { day, money } from './teeth';

const XRAY_TYPES: { value: DentalXrayType; label: string }[] = [
  { value: 'Iopa', label: 'IOPA' },
  { value: 'Bitewing', label: 'Bitewing' },
  { value: 'Opg', label: 'OPG' },
  { value: 'Occlusal', label: 'Occlusal' },
  { value: 'Cbct', label: 'CBCT' },
  { value: 'Photo', label: 'Clinical photo' },
];
const typeLabel = (t: DentalXrayType) => XRAY_TYPES.find((x) => x.value === t)?.label ?? t;
const MAX_BYTES = 8 * 1024 * 1024;
const today = () => new Date().toISOString().slice(0, 10);

interface Picture { contentType: string; fileName: string; dataBase64: string }

/** A chosen file as the API takes it - base64 in the JSON. */
function readPicture(file: File): Promise<Picture> {
  return new Promise((resolve, reject) => {
    if (file.size > MAX_BYTES) { reject(new Error('The picture is larger than 8 MB.')); return; }
    const reader = new FileReader();
    reader.onload = () => resolve({ contentType: file.type || 'application/octet-stream', fileName: file.name, dataBase64: String(reader.result) });
    reader.onerror = () => reject(new Error('The picture could not be read.'));
    reader.readAsDataURL(file);
  });
}

/**
 * The clinic's own X-rays - IOPA, OPG, bitewing - with the picture from the sensor or a
 * photo of the film, what was seen, and the charge, which goes onto a case as a line.
 */
export function XraysTab({ patient, cases, marks, onStatus, onCaseChanged }: {
  patient: PatientLookup;
  cases: DentalCase[];
  marks: Record<string, DentalToothCondition>;
  onStatus: (message: string) => void;
  /** An X-ray charge went on, or came off, a case. */
  onCaseChanged: () => Promise<void>;
}) {
  const [xrays, setXrays] = useState<DentalXray[]>([]);
  const [viewing, setViewing] = useState<DentalXray | null>(null);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const attachRef = useRef<HTMLInputElement>(null);
  const [attachTo, setAttachTo] = useState<DentalXray | null>(null);

  const load = useCallback(async () => {
    try {
      setXrays(await api.get<DentalXray[]>(`/api/dentist/patients/${patient.id}/xrays`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the X-rays.');
    }
  }, [patient.id]);
  useLoad(load);

  const caseName = (id: string | null) => {
    const c = cases.find((x) => x.id === id);
    return c ? `${c.procedureName ?? c.packageName}${c.toothNumber ? ` · ${c.toothNumber}` : ''}` : null;
  };

  const remove = (x: DentalXray) => {
    if (!window.confirm(`Remove the ${typeLabel(x.type)} of ${day(x.takenOn)}?${x.chargeLineId ? ' Its charge comes off the case too.' : ''}`)) return;
    void (async () => {
      setError(null);
      try {
        await api.post(`/api/dentist/xrays/${x.id}/remove`);
        await load();
        if (x.chargeLineId) await onCaseChanged();
        onStatus('X-ray removed.');
      } catch (err) {
        setError(err instanceof ApiError ? err.message : 'Could not remove the X-ray.');
      }
    })();
  };

  const attach = async (file: File | undefined) => {
    const target = attachTo;
    setAttachTo(null);
    if (!file || !target) return;
    setError(null);
    try {
      await api.post(`/api/dentist/xrays/${target.id}/image`, await readPicture(file));
      await load();
      onStatus('Picture added.');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not add the picture.');
    }
  };

  return (
    <>
      {error && <p className="auth-error">{error}</p>}
      {adding ? (
        <XrayEditor
          patient={patient}
          cases={cases}
          marks={marks}
          onClose={() => setAdding(false)}
          onSaved={async (charged, message) => {
            await load();
            if (charged) await onCaseChanged();
            setAdding(false);
            onStatus(message);
          }}
        />
      ) : (
        <section className="card">
          <div className="card-head-row">
            <h2>X-rays</h2>
            <button type="button" onClick={() => setAdding(true)}>Add X-ray</button>
          </div>
          <table className="rc-5">
            <thead><tr><th>Date</th><th>Type</th><th>Teeth</th><th>Findings</th><th>Charge</th><th></th></tr></thead>
            <tbody>
              {xrays.map((x) => (
                <tr key={x.id}>
                  <td>{day(x.takenOn)}</td>
                  <td>{typeLabel(x.type)}</td>
                  <td>{x.teeth ?? '—'}</td>
                  <td>{x.findings ?? '—'}</td>
                  <td>{x.charge > 0 ? <>{money(x.charge)}<div className="hint">{caseName(x.caseId) ?? 'on a case'}</div></> : '—'}</td>
                  <td><div className="row-actions">
                    {x.hasImage
                      ? <button type="button" onClick={() => setViewing(x)}>View</button>
                      : <button type="button" className="ghost" onClick={() => { setAttachTo(x); attachRef.current?.click(); }}>Add picture</button>}
                    <button type="button" className="ghost" onClick={() => remove(x)}>Remove</button>
                  </div></td>
                </tr>
              ))}
              {xrays.length === 0 && <tr><td colSpan={6}>No X-rays for this patient yet.</td></tr>}
            </tbody>
          </table>
          <input
            ref={attachRef}
            type="file"
            accept="image/*,application/pdf"
            hidden
            onChange={(e) => { void attach(e.target.files?.[0]); e.target.value = ''; }}
          />
        </section>
      )}
      {viewing && <XrayViewer xray={viewing} onClose={() => setViewing(null)} />}
    </>
  );
}

function XrayEditor({ patient, cases, marks, onSaved, onClose }: {
  patient: PatientLookup;
  cases: DentalCase[];
  marks: Record<string, DentalToothCondition>;
  onSaved: (charged: boolean, message: string) => Promise<void>;
  onClose: () => void;
}) {
  const open = cases.filter((c) => c.status === 'Planned' || c.status === 'InProgress');
  const [type, setType] = useState<DentalXrayType>('Iopa');
  const [teeth, setTeeth] = useState('');
  const [takenOn, setTakenOn] = useState(today());
  const [findings, setFindings] = useState('');
  const [charge, setCharge] = useState('0');
  const [caseId, setCaseId] = useState(open.length === 1 ? open[0].id : '');
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const amount = Number(charge) || 0;

  const save = async () => {
    if (amount > 0 && !caseId) { setError('Choose the case to charge the X-ray to, or leave the charge at 0.'); return; }
    setBusy(true);
    setError(null);
    try {
      const image = file ? await readPicture(file) : null;
      await api.post('/api/dentist/xrays', {
        patientId: patient.id, caseId: caseId || null, type, teeth: teeth.trim() || null,
        takenOn: takenOn ? `${takenOn}T00:00:00` : null, findings: findings.trim() || null, charge: amount, image,
      });
      await onSaved(amount > 0, amount > 0 ? `X-ray saved and ${money(amount)} added to the case.` : 'X-ray saved.');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save the X-ray.');
      setBusy(false);
    }
  };

  return (
    <section className="card">
      <h2>Add X-ray</h2>
      {error && <p className="auth-error">{error}</p>}
      <div className="settings-form">
        <div className="settings-row">
          <label htmlFor="xr-type">Type</label>
          <select id="xr-type" value={type} onChange={(e) => setType(e.target.value as DentalXrayType)}>
            {XRAY_TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
          </select>
        </div>
        <div className="settings-row">
          <label htmlFor="xr-teeth">Teeth</label>
          <TeethField id="xr-teeth" value={teeth} marks={marks} onChange={setTeeth} />
        </div>
        <div className="settings-row">
          <label htmlFor="xr-date">Taken on</label>
          <input id="xr-date" type="date" value={takenOn} onChange={(e) => setTakenOn(e.target.value)} />
        </div>
        <div className="settings-row">
          <label htmlFor="xr-file">Picture</label>
          <input id="xr-file" type="file" accept="image/*,application/pdf" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
          <p className="hint">From the sensor, or a phone photo of the film. JPG, PNG or PDF, up to 8 MB. Can be added later.</p>
        </div>
        <div className="settings-row span-2">
          <label htmlFor="xr-findings">Findings</label>
          <textarea id="xr-findings" rows={2} value={findings} onChange={(e) => setFindings(e.target.value)} placeholder="e.g. periapical radiolucency 36, mesial root" />
        </div>
        <div className="settings-row">
          <label htmlFor="xr-charge">Charge</label>
          <input id="xr-charge" type="number" min={0} step="0.01" value={charge} onChange={(e) => setCharge(e.target.value)} />
          <p className="hint">0 for no charge. A charge goes onto the case below as its own line.</p>
        </div>
        <div className="settings-row">
          <label htmlFor="xr-case">Case</label>
          <select id="xr-case" value={caseId} onChange={(e) => setCaseId(e.target.value)}>
            <option value="">— none —</option>
            {open.map((c) => <option key={c.id} value={c.id}>{c.procedureName ?? c.packageName}{c.toothNumber ? ` · ${c.toothNumber}` : ''}</option>)}
          </select>
          {open.length === 0 && amount > 0 && <p className="hint warn">No open case to charge to - open a case first, or leave the charge at 0.</p>}
        </div>
      </div>
      <div className="settings-actions">
        <button type="button" disabled={busy} onClick={() => void save()}>Save X-ray</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  );
}

function XrayViewer({ xray, onClose }: { xray: DentalXray; onClose: () => void }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  const [zoom, setZoom] = useState(1);
  const cardRef = useModalBehaviour(onClose);

  useEffect(() => {
    let made: string | null = null;
    let live = true;
    void fetchBlobUrl(`/api/dentist/xrays/${xray.id}/image`)
      .then((u) => { made = u; if (live) setUrl(u); else URL.revokeObjectURL(u); })
      .catch(() => { if (live) setFailed(true); });
    return () => { live = false; if (made) URL.revokeObjectURL(made); };
  }, [xray.id]);

  const isPdf = xray.imageContentType === 'application/pdf';

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="X-ray">
      <div className="overlay-card wide" ref={cardRef}>
        <div className="overlay-head">
          <h2>{typeLabel(xray.type)}{xray.teeth ? ` · ${xray.teeth}` : ''} <span className="hint">· {day(xray.takenOn)}</span></h2>
        </div>
        <div className="overlay-body xray-view">
          {failed && <p className="auth-error">The picture could not be loaded.</p>}
          {!url && !failed && <p className="hint">Loading…</p>}
          {url && (isPdf
            ? <iframe title="X-ray" src={url} className="xray-pdf" />
            : <img src={url} alt={`${typeLabel(xray.type)} X-ray`} style={{ transform: `scale(${zoom})` }} />)}
          {xray.findings && <p><strong>Findings:</strong> {xray.findings}</p>}
        </div>
        <div className="overlay-actions">
          <button type="button" className="ghost" onClick={onClose}>Close</button>
          {!isPdf && (
            <>
              <button type="button" className="ghost" onClick={() => setZoom((z) => Math.min(4, z + 0.5))}>Zoom in</button>
              <button type="button" className="ghost" onClick={() => setZoom((z) => Math.max(1, z - 0.5))}>Zoom out</button>
            </>
          )}
          {url && <a className="xray-download" href={url} download={xray.imageFileName ?? 'xray'}>Download</a>}
        </div>
      </div>
    </div>
  );
}
