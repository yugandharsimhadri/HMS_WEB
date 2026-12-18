import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type {
  ClinicProfile, ClinicUser, Doctor, DoctorSpeciality, DocumentTheme, GeneralSettings, LabReportFormat,
  PharmacyProfile, TemporaryPasswordResponse, WaitingDisplaySettings,
} from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { useSettings } from '../settings/SettingsContext';
import { StaffEditorDialog } from '../settings/StaffEditorDialog';
import { DoctorEditorDialog } from '../settings/DoctorEditorDialog';
import { DataHealthTab } from '../settings/DataHealthTab';
import { useLoad } from '../shell/useLoad';

type Tab = 'clinic' | 'pharmacy' | 'doctors' | 'staff' | 'branding' | 'modules' | 'health';

const TABS: { id: Tab; label: string }[] = [
  { id: 'clinic', label: 'Clinic' },
  { id: 'pharmacy', label: 'Pharmacy' },
  { id: 'doctors', label: 'Doctors' },
  // Distinct from Doctors on purpose: a doctor is someone a visit is booked
  // against, a user is someone who signs in. Most clinics have people who
  // are one and not the other.
  { id: 'staff', label: 'Staff logins' },
  { id: 'branding', label: 'Document branding' },
  { id: 'modules', label: 'Features' },
  { id: 'health', label: 'Data health' },
];

/**
 * Print size as a few named steps rather than a free number box.
 *
 * The underlying field is a delta in points, and a box would invite "20",
 * which produces a prescription with three words on it. These are the range
 * that still lays out.
 */
const FONT_SIZE_STEPS: { delta: number; label: string }[] = [
  { delta: -1, label: 'Smaller' },
  { delta: 0, label: 'Normal' },
  { delta: 1, label: 'Larger' },
  { delta: 2, label: 'Largest' },
];

/**
 * The roles that repeat across all nine printed documents, in the order they
 * appear down a page. Anything not listed here — the "Rx" mark, a section
 * heading — is a proportion within one document rather than a house style,
 * and still moves with the print size adjustment.
 */
const ELEMENT_SIZES: { key: keyof typeof DESKTOP_SIZES; label: string }[] = [
  { key: 'letterheadNameSize', label: 'Clinic name' },
  { key: 'contactLineSize', label: 'Address & phone' },
  { key: 'documentKindSize', label: 'Document title' },
  { key: 'bodyTextSize', label: 'Body text' },
  { key: 'tableHeaderSize', label: 'Table headings' },
  { key: 'tableRowSize', label: 'Table rows' },
  { key: 'totalsSize', label: 'Amount total' },
  { key: 'footerSize', label: 'Footer & notes' },
];

/** The desktop's own sizes, which are also the server's defaults. */
const DESKTOP_SIZES = {
  letterheadNameSize: 15,
  contactLineSize: 8,
  documentKindSize: 8.6,
  bodyTextSize: 9,
  tableHeaderSize: 7.6,
  tableRowSize: 8.4,
  totalsSize: 13,
  footerSize: 7.4,
};

function SavedNotice({ shown }: { shown: boolean }) {
  return shown ? <p className="hint">Saved.</p> : null;
}

function useSavedFlash(): [boolean, () => void] {
  const [saved, setSaved] = useState(false);
  const flash = () => {
    setSaved(true);
    setTimeout(() => setSaved(false), 2000);
  };
  return [saved, flash];
}

export function SettingsPage() {
  const [tab, setTab] = useState<Tab>('clinic');

  return (
    <div className="page">
      <h1>Settings</h1>

      <div className="tabs">
        {TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            className={t.id === tab ? 'tab active' : 'tab'}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {tab === 'clinic' && <ClinicTab />}
      {tab === 'pharmacy' && <PharmacyTab />}
      {tab === 'doctors' && <DoctorsTab />}
      {tab === 'staff' && <StaffTab />}
      {tab === 'branding' && <BrandingTab />}
      {tab === 'modules' && <ModulesTab />}
      {tab === 'modules' && <WaitingDisplayCard />}
      {tab === 'health' && <DataHealthTab />}
    </div>
  );
}

/**
 * Staff logins.
 *
 * Until this existed a clinic had exactly one account, so the receptionist
 * and the pharmacist both signed in as the owner and every row's "created
 * by" named the owner regardless of who did the work. That is what this
 * fixes; the roles were always there.
 *
 * Admin-only, and the API enforces it independently — a non-admin gets 403
 * from every call here, not just a hidden tab.
 */
function StaffTab() {
  const { session } = useAuth();
  const [users, setUsers] = useState<ClinicUser[]>([]);
  const [editing, setEditing] = useState<ClinicUser | null | undefined>(undefined);
  const [issued, setIssued] = useState<TemporaryPasswordResponse | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  // The clinic half of every username here, taken from the signed-in user's
  // own — the server appends the same thing, this only shows it.
  const clinicCode = session?.username.slice(session.username.lastIndexOf('@') + 1) ?? '';

  // Memoized because useLoad depends on its identity: a fresh function every
  // render would re-fetch the staff list on every render.
  const load = useCallback(async () => {
    try {
      setUsers(await api.get<ClinicUser[]>('/api/users'));
      setError(null);
    } catch (err) {
      setError(err instanceof ApiError && err.status === 403
        ? 'Only an Admin can manage staff logins.'
        : 'Could not load the staff list.');
    }
  }, []);

  useLoad(load);

  const resetPassword = async (u: ClinicUser) => {
    if (!window.confirm(
      `Reset the password for ${u.username}?\n\n` +
      'Their current password stops working immediately. You will be shown a temporary one to give them.')) return;

    setError(null);
    try {
      setIssued(await api.post<TemporaryPasswordResponse>(`/api/users/${u.id}/reset-password`, {}));
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not reset that password.');
    }
  };

  return (
    <section className="settings-form">
      <p className="hint">
        Everyone who signs in. A person's username is their name plus your clinic code
        — <strong>@{clinicCode}</strong> is added automatically.
      </p>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      {/* Shown once. It is hashed the moment it is issued and cannot be
          retrieved again — losing it means issuing another. */}
      {issued && issued.temporaryPassword && (
        <div className="card issued-password">
          <h3>Temporary password for {issued.username}</h3>
          <p className="issued-value">{issued.temporaryPassword}</p>
          <p className="hint">
            Give this to them now — it is not stored and cannot be shown again. They will be asked to
            choose their own the moment they sign in.
          </p>
          <button type="button" className="ghost" onClick={() => setIssued(null)}>Done</button>
        </div>
      )}

      <div className="inline-form">
        <button type="button" className="primary" onClick={() => setEditing(null)}>+ Add someone</button>
      </div>

      <table>
        <thead>
          <tr><th>Username</th><th>Name</th><th>Role</th><th>Last signed in</th><th></th></tr>
        </thead>
        <tbody>
          {users.map((u) => (
            <tr key={u.id} className={u.isActive ? undefined : 'row-inactive'}>
              <td>
                {u.username}
                {u.isYou && <span className="hint"> · you</span>}
                {!u.isActive && <span className="hint"> · disabled</span>}
                {u.mustChangePassword && <div className="hint">must choose a new password</div>}
              </td>
              <td>{u.displayName}</td>
              <td>{u.role}</td>
              <td>{u.lastLoginOn ? new Date(u.lastLoginOn).toLocaleString() : 'never'}</td>
              <td className="row-actions">
                <button type="button" className="ghost" onClick={() => setEditing(u)}>Edit</button>
                <button type="button" className="ghost" onClick={() => void resetPassword(u)}>
                  Reset password
                </button>
              </td>
            </tr>
          ))}
          {users.length === 0 && <tr><td colSpan={5}>Nobody yet.</td></tr>}
        </tbody>
      </table>

      {editing !== undefined && (
        <StaffEditorDialog
          existing={editing}
          clinicCode={clinicCode}
          onClose={() => setEditing(undefined)}
          onSaved={async (message, temporary) => {
            setEditing(undefined);
            await load();
            setStatus(message);
            if (temporary?.temporaryPassword) setIssued(temporary);
          }}
        />
      )}
    </section>
  );
}

function ClinicTab() {
  const { general } = useSettings();
  const [profile, setProfile] = useState<ClinicProfile | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, flash] = useSavedFlash();

  useEffect(() => {
    void api.get<ClinicProfile>('/api/settings/clinic').then(setProfile);
  }, []);

  const onSave = async (e: FormEvent) => {
    e.preventDefault();
    if (!profile) return;
    setError(null);
    try {
      await api.post('/api/settings/clinic', profile);
      flash();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save.');
    }
  };

  if (!profile) return <p className="hint">Loading…</p>;

  return (
    <form className="card settings-form" onSubmit={onSave}>
      <label>
        Clinic name
        <input value={profile.name} onChange={(e) => setProfile({ ...profile, name: e.target.value })} />
      </label>
      <label>
        Address line 1
        <input value={profile.addressLine} onChange={(e) => setProfile({ ...profile, addressLine: e.target.value })} />
      </label>
      <label>
        Address line 2
        <input
          value={profile.addressLine2}
          onChange={(e) => setProfile({ ...profile, addressLine2: e.target.value })}
        />
      </label>
      <label>
        Phone
        <input value={profile.phone} onChange={(e) => setProfile({ ...profile, phone: e.target.value })} />
      </label>
      <label className="checkbox-label">
        <input
          type="checkbox"
          checked={profile.gstRegistered}
          onChange={(e) => setProfile({ ...profile, gstRegistered: e.target.checked })}
        />
        GST registered
      </label>
      {profile.gstRegistered && (
        <label>
          GSTIN
          <input value={profile.gstin} onChange={(e) => setProfile({ ...profile, gstin: e.target.value })} />
        </label>
      )}
      <div className="settings-row">
        <label>
          Morning from
          <input
            type="time"
            value={profile.morningFrom}
            onChange={(e) => setProfile({ ...profile, morningFrom: e.target.value })}
          />
        </label>
        <label>
          Morning to
          <input
            type="time"
            value={profile.morningTo}
            onChange={(e) => setProfile({ ...profile, morningTo: e.target.value })}
          />
        </label>
        <label>
          Evening from
          <input
            type="time"
            value={profile.eveningFrom}
            onChange={(e) => setProfile({ ...profile, eveningFrom: e.target.value })}
          />
        </label>
        <label>
          Evening to
          <input
            type="time"
            value={profile.eveningTo}
            onChange={(e) => setProfile({ ...profile, eveningTo: e.target.value })}
          />
        </label>
      </div>
      <label className="span-2">
        Footer text (prescription / fee receipt)
        <input value={profile.footerText} onChange={(e) => setProfile({ ...profile, footerText: e.target.value })} />
      </label>

      {general?.pathologyLabEnabled && (
        <>
          <h3>Lab report signatory</h3>
          <p className="hint">Signs at the foot of every lab report. Leave the name empty for no signature.</p>
          <div className="settings-row">
            <label>
              Name
              <input
                placeholder="Dr. R. Rao"
                value={profile.labSignatoryName ?? ''}
                onChange={(e) => setProfile({ ...profile, labSignatoryName: e.target.value })}
              />
            </label>
            <label>
              Qualification
              <input
                placeholder="MD (Pathology)"
                value={profile.labSignatoryQualification ?? ''}
                onChange={(e) => setProfile({ ...profile, labSignatoryQualification: e.target.value })}
              />
            </label>
            <label>
              Designation
              <input
                placeholder="Consultant Pathologist"
                value={profile.labSignatoryDesignation ?? ''}
                onChange={(e) => setProfile({ ...profile, labSignatoryDesignation: e.target.value })}
              />
            </label>
          </div>
        </>
      )}

      {error && <p className="auth-error">{error}</p>}
      <div className="settings-actions">
        <button type="submit">Save</button>
        <SavedNotice shown={saved} />
      </div>
    </form>
  );
}

function PharmacyTab() {
  const [profile, setProfile] = useState<PharmacyProfile | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, flash] = useSavedFlash();

  useEffect(() => {
    void api.get<PharmacyProfile>('/api/settings/pharmacy').then(setProfile);
  }, []);

  const onSave = async (e: FormEvent) => {
    e.preventDefault();
    if (!profile) return;
    setError(null);
    try {
      await api.post('/api/settings/pharmacy', profile);
      flash();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save.');
    }
  };

  if (!profile) return <p className="hint">Loading…</p>;

  return (
    <form className="card settings-form" onSubmit={onSave}>
      <label>
        Pharmacy name
        <input value={profile.name} onChange={(e) => setProfile({ ...profile, name: e.target.value })} />
      </label>
      <label>
        Address line 1
        <input value={profile.addressLine} onChange={(e) => setProfile({ ...profile, addressLine: e.target.value })} />
      </label>
      <label>
        Address line 2
        <input
          value={profile.addressLine2}
          onChange={(e) => setProfile({ ...profile, addressLine2: e.target.value })}
        />
      </label>
      <label>
        Phone
        <input value={profile.phone} onChange={(e) => setProfile({ ...profile, phone: e.target.value })} />
      </label>
      <label className="checkbox-label">
        <input
          type="checkbox"
          checked={profile.gstRegistered}
          onChange={(e) => setProfile({ ...profile, gstRegistered: e.target.checked })}
        />
        GST registered
      </label>
      {profile.gstRegistered && (
        <label>
          GSTIN
          <input value={profile.gstin} onChange={(e) => setProfile({ ...profile, gstin: e.target.value })} />
        </label>
      )}
      <label>
        Drug licence no.
        <input
          value={profile.drugLicenceNo}
          onChange={(e) => setProfile({ ...profile, drugLicenceNo: e.target.value })}
        />
      </label>
      <label>
        Pharmacist name
        <input
          value={profile.pharmacistName}
          onChange={(e) => setProfile({ ...profile, pharmacistName: e.target.value })}
        />
      </label>
      <label className="span-2">
        Footer text (medicine bill)
        <input value={profile.footerText} onChange={(e) => setProfile({ ...profile, footerText: e.target.value })} />
      </label>

      {error && <p className="auth-error">{error}</p>}
      <div className="settings-actions">
        <button type="submit">Save</button>
        <SavedNotice shown={saved} />
      </div>
    </form>
  );
}

/**
 * The speciality master: what a doctor's speciality is picked from. Built-in
 * ones keep their code (which features key off) whatever they are renamed to;
 * the clinic can add its own. Renaming updates every doctor who has it.
 */
function SpecialitiesCard({ onChanged }: { onChanged: () => void }) {
  const [list, setList] = useState<DoctorSpeciality[]>([]);
  const [adding, setAdding] = useState('');
  const [renaming, setRenaming] = useState<{ id: string; name: string } | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  const load = () => {
    void api.get<DoctorSpeciality[]>('/api/doctors/specialities?includeInactive=true')
      .then(setList)
      .catch((err) => setError(err instanceof ApiError ? err.message : 'Could not load the specialities.'));
  };
  useEffect(load, []);

  const save = async (body: { id: string | null; name: string; active: boolean }, done: string) => {
    setError(null);
    try {
      await api.post<DoctorSpeciality>('/api/doctors/specialities', body);
      setStatus(done);
      setRenaming(null);
      setAdding('');
      load();
      onChanged();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the speciality.');
    }
  };

  return (
    <section className="specialities">
      <h3>Specialities</h3>
      <p className="hint">A doctor's speciality is picked from this list. General Physician is the default and stays on.</p>
      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}
      <form className="inline-form" onSubmit={(e) => {
        e.preventDefault();
        if (adding.trim()) void save({ id: null, name: adding.trim(), active: true }, `${adding.trim()} added.`);
      }}>
        <input value={adding} onChange={(e) => setAdding(e.target.value)} placeholder="New speciality" maxLength={100} />
        <button type="submit" disabled={!adding.trim()}>+ Add speciality</button>
      </form>
      <table>
        <thead><tr><th>Speciality</th><th>Kind</th><th>Status</th><th></th></tr></thead>
        <tbody>
          {list.map((s) => (
            <tr key={s.id} className={s.active ? undefined : 'row-inactive'}>
              <td>
                {renaming?.id === s.id ? (
                  <form className="inline-form" onSubmit={(e) => {
                    e.preventDefault();
                    if (renaming.name.trim()) void save({ id: s.id, name: renaming.name.trim(), active: s.active }, `Renamed to ${renaming.name.trim()}.`);
                  }}>
                    <input autoFocus value={renaming.name} maxLength={100} onChange={(e) => setRenaming({ id: s.id, name: e.target.value })} />
                    <button type="submit">Save</button>
                    <button type="button" className="ghost" onClick={() => setRenaming(null)}>Cancel</button>
                  </form>
                ) : s.name}
              </td>
              <td><span className="hint">{s.isSystem ? 'Built in' : 'Added by the clinic'}</span></td>
              <td><span className="badge">{s.active ? 'Active' : 'Switched off'}</span></td>
              <td className="row-actions">
                {renaming?.id !== s.id && <button type="button" className="ghost" onClick={() => setRenaming({ id: s.id, name: s.name })}>Rename</button>}
                {s.code !== 'general-physician' && (
                  <button type="button" className="ghost" onClick={() => void save({ id: s.id, name: s.name, active: !s.active }, `${s.name} ${s.active ? 'switched off' : 'switched on'}.`)}>
                    {s.active ? 'Switch off' : 'Switch on'}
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

function DoctorsTab() {
  const [doctors, setDoctors] = useState<Doctor[]>([]);
  const [editing, setEditing] = useState<Doctor | null | undefined>(undefined); // undefined = closed
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  const load = () => {
    // Inactive doctors included, unlike the booking pickers elsewhere — this
    // is the one screen that has to be able to reactivate one.
    void api.get<Doctor[]>('/api/doctors?includeInactive=true')
      .then(setDoctors)
      .catch((err) => setError(err instanceof ApiError ? err.message : 'Could not load the doctor list.'));
  };

  useEffect(load, []);

  return (
    <div className="card settings-form">
      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      <div className="inline-form">
        <button type="button" className="primary" onClick={() => setEditing(null)}>+ Add doctor</button>
      </div>

      <table className="rc-5">
        <thead>
          <tr>
            <th>Name</th>
            <th>Speciality</th>
            <th>Registration no.</th>
            <th>Token</th>
            <th>Fee</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {doctors.map((d) => (
            <tr key={d.id} className={d.isActive ? undefined : 'row-inactive'}>
              <td>
                {d.name}
                {!d.isActive && <span className="hint"> · inactive</span>}
              </td>
              <td>{d.speciality ?? ''}</td>
              <td>{d.registrationNo ?? ''}</td>
              <td>{d.tokenPrefix ? `${d.tokenPrefix}-1` : <span className="hint">set at the first visit</span>}</td>
              <td>{d.consultationFee.toFixed(2)}</td>
              <td className="row-actions">
                <button type="button" className="ghost" onClick={() => setEditing(d)}>Edit</button>
              </td>
            </tr>
          ))}
          {doctors.length === 0 && (
            <tr>
              <td colSpan={6}>No doctors yet.</td>
            </tr>
          )}
        </tbody>
      </table>

      <SpecialitiesCard onChanged={load} />

      {editing !== undefined && (
        <DoctorEditorDialog
          existing={editing}
          onClose={() => setEditing(undefined)}
          onSaved={(message) => {
            setEditing(undefined);
            load();
            setStatus(message);
          }}
        />
      )}
    </div>
  );
}

function BrandingTab() {
  const [theme, setTheme] = useState<DocumentTheme | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, flash] = useSavedFlash();

  useEffect(() => {
    void api.get<DocumentTheme>('/api/settings/document-theme').then(setTheme);
  }, []);

  const onSave = async (e: FormEvent) => {
    e.preventDefault();
    if (!theme) return;
    setError(null);
    try {
      await api.post('/api/settings/document-theme', theme);
      flash();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save.');
    }
  };

  /**
   * Reads the chosen image straight into the theme as a data URI.
   *
   * Bounded hard at 200 KB. The logo is embedded in every document the clinic
   * prints, so a 4 MB photograph of a signboard would be carried into every
   * prescription, receipt and invoice for as long as it is set.
   */
  const chooseLogo = (file: File) => {
    setError(null);

    if (!file.type.startsWith('image/')) {
      setError('Choose an image file — a PNG or JPG.');
      return;
    }
    if (file.size > 200 * 1024) {
      setError(`That image is ${Math.round(file.size / 1024)} KB. Logos are limited to 200 KB, because ` +
               'this one is embedded in every document the clinic prints. Scale it down and try again.');
      return;
    }

    const reader = new FileReader();
    reader.onload = () => setTheme((t) => (t ? {
      ...t,
      logoBase64: String(reader.result),
      logoContentType: file.type,
    } : t));
    reader.onerror = () => setError('That file could not be read.');
    reader.readAsDataURL(file);
  };

  if (!theme) return <p className="hint">Loading…</p>;

  return (
    <form className="card settings-form" onSubmit={onSave}>
      <div className="settings-row span-all">
        <label>Clinic logo</label>
        <p className="hint">
          Printed on the left of the letterhead of every prescription, receipt, invoice and report.
        </p>

        {theme.logoBase64 ? (
          <div className="logo-preview">
            <img src={theme.logoBase64} alt="Clinic logo" />
            <button
              type="button"
              className="ghost"
              onClick={() => setTheme({ ...theme, logoBase64: null, logoContentType: null })}
            >
              Remove
            </button>
          </div>
        ) : (
          <p className="hint">No logo — documents print with the clinic's name alone.</p>
        )}

        <input
          type="file"
          accept="image/png,image/jpeg,image/webp"
          onChange={(e) => {
            const file = e.target.files?.[0];
            if (file) chooseLogo(file);
            // Cleared so choosing the same file twice still fires.
            e.target.value = '';
          }}
        />
        <p className="hint">PNG or JPG, up to 200 KB. Remember to Save.</p>
      </div>

      <label className="checkbox-label span-2">
        <input
          type="checkbox"
          checked={theme.printLetterhead}
          onChange={(e) => setTheme({ ...theme, printLetterhead: e.target.checked })}
        />
        Header
      </label>
      <p className="hint span-2">
        The clinic's name, address, phone and logo at the top of every printed document. Turn it off
        when you print on your own pre-printed letterhead paper - the space is left blank for it, so
        nothing below moves. The document's own title ("CASH RECEIPT") still prints either way. On a
        pathology report the footer goes too, and the foot of the page is left clear for yours.
      </p>

      <label className="span-2">
        Lab report format
        <select
          value={theme.labReportFormat}
          onChange={(e) => setTheme({ ...theme, labReportFormat: e.target.value as LabReportFormat })}
        >
          <option value="A">Format A — boxed panels, abnormal summary, H/L marks</option>
          <option value="B">Format B — one column per test under a department heading</option>
          <option value="C">Format C — ruled detail box, serif type, signed END OF REPORT</option>
        </select>
      </label>
      <p className="hint span-2">
        Which layout a pathology report prints in. <strong>Format A</strong> groups the patient and
        sample details into boxes, marks abnormal results in red with an H or an L, and ends with a
        summary of them. <strong>Format B</strong> is the sheet most reference labs
        here send out: each test under its department heading, the reference range in the last
        column, an out-of-range value simply in bold, and room at the top for pre-printed
        letterhead. <strong>Format C</strong> opens with a ruled box of patient and billing
        details, is set in a serif face throughout, and closes each report with END OF REPORT above
        the technician and pathologist sign-off. Only the report changes - the lab receipt prints
        the same either way.
      </p>

      <label className="span-2">
        Shared footer (used when a clinic/pharmacy footer is blank)
        <input value={theme.footer} onChange={(e) => setTheme({ ...theme, footer: e.target.value })} />
      </label>
      <label>
        Print font family
        <input
          value={theme.printFontFamily ?? ''}
          placeholder="Segoe UI"
          onChange={(e) => setTheme({ ...theme, printFontFamily: e.target.value || null })}
        />
      </label>
      <label>
        Title font family
        <input
          value={theme.titleFontFamily ?? ''}
          placeholder="Same as print font"
          onChange={(e) => setTheme({ ...theme, titleFontFamily: e.target.value || null })}
        />
      </label>

      {/* An adjustment, not an absolute size. Every printed document is laid
          out around the sizes the desktop uses, and a nudge moves all of them
          together — which keeps a receipt looking like a receipt instead of
          letting one field grow out of proportion to the rest. */}
      <div className="settings-row">
        <label>Print size</label>
        <div className="inline-form">
          {FONT_SIZE_STEPS.map((s) => (
            <button
              key={s.delta}
              type="button"
              className={theme.printFontSizeDelta === s.delta ? 'pill active' : 'pill'}
              onClick={() => setTheme({ ...theme, printFontSizeDelta: s.delta })}
            >
              {s.label}
            </button>
          ))}
        </div>
        <p className="hint">
          Applies to every document — prescriptions, receipts, invoices, reports. Normal matches the
          desktop exactly; the others shift every size on the page by the same amount.
        </p>
      </div>

      <div className="settings-row">
        <label>Clinic name size</label>
        <div className="inline-form">
          {FONT_SIZE_STEPS.map((s) => (
            <button
              key={s.delta}
              type="button"
              className={theme.titleFontSizeDelta === s.delta ? 'pill active' : 'pill'}
              onClick={() => setTheme({ ...theme, titleFontSizeDelta: s.delta })}
            >
              {s.label}
            </button>
          ))}
        </div>
        <p className="hint">
          On top of the print size, for the clinic's name in the letterhead alone — the one line a clinic
          usually wants larger than everything else.
        </p>
      </div>

      {/* The absolute sizes. The two settings above move the whole page at
          once, which is what most clinics want; this is for the one that has
          a printer, a paper size and an opinion of its own. Defaults are the
          desktop's numbers, so an untouched install prints an identical page. */}
      <div className="settings-block">
        <span className="field-title">Element sizes</span>
        <div className="size-grid">
          {ELEMENT_SIZES.map((el) => (
            <label key={el.key} className="size-field">
              <span>{el.label}</span>
              <input
                type="number"
                min={4}
                max={40}
                step={0.1}
                value={theme[el.key]}
                onChange={(e) =>
                  setTheme({ ...theme, [el.key]: Number(e.target.value) })
                }
              />
              <span className="size-unit">pt</span>
            </label>
          ))}
        </div>
        <p className="hint">
          Points, before the print size adjustment above is added. The identity grid under the
          letterhead follows the table sizes — its label sits just under the table header and its
          value just under the table row, which is what makes it read as a grid.
        </p>
        <button type="button" className="pill" onClick={() => setTheme({ ...theme, ...DESKTOP_SIZES })}>
          Reset to desktop defaults
        </button>
      </div>

      {error && <p className="auth-error">{error}</p>}
      <div className="settings-actions">
        <button type="submit">Save</button>
        <SavedNotice shown={saved} />
      </div>
    </form>
  );
}

const MODULE_TOGGLES: { key: keyof GeneralSettings; label: string; description: string }[] = [
  { key: 'opdEnabled', label: 'OPD', description: 'Queue, consultations, prescriptions' },
  { key: 'pharmacyEnabled', label: 'Pharmacy', description: 'Counter billing and stock' },
  { key: 'diagnosticsEnabled', label: 'Diagnostics', description: 'Flat named-test billing' },
  { key: 'appointmentsEnabled', label: 'Appointments', description: 'Advance booking and check-in' },
  { key: 'pediatricsEnabled', label: 'Pediatrics', description: 'Vaccines and growth chart' },
  { key: 'gynecologyEnabled', label: 'Gynecology', description: 'Antenatal care - confidential details for Doctor and Admin logins only' },
  { key: 'dentistEnabled', label: 'Dentist', description: 'Cases, sittings and payments' },
  { key: 'pathologyLabEnabled', label: 'Pathology Lab', description: 'Analyte-level lab reports' },
  { key: 'inpatientEnabled', label: 'In-patients', description: 'Admissions, beds, IP bill and discharge' },
];

/** One limit, and the concession a bill starts with, per kind of bill; shown only while its module is on. */
const CONCESSION_LIMITS: { key: keyof GeneralSettings; startKey: keyof GeneralSettings; label: string; shown: (g: GeneralSettings) => boolean }[] = [
  { key: 'concessionMaxOpdPercent', startKey: 'concessionDefaultOpdPercent', label: 'OPD fee', shown: (g) => g.opdEnabled },
  { key: 'concessionMaxPharmacyPercent', startKey: 'concessionDefaultPharmacyPercent', label: 'Pharmacy bill', shown: (g) => g.pharmacyEnabled },
  { key: 'concessionMaxDiagnosticsPercent', startKey: 'concessionDefaultDiagnosticsPercent', label: 'Diagnostics bill', shown: (g) => g.diagnosticsEnabled },
  { key: 'concessionMaxLabPercent', startKey: 'concessionDefaultLabPercent', label: 'Lab bill', shown: (g) => g.pathologyLabEnabled },
  { key: 'concessionMaxProceduresPercent', startKey: 'concessionDefaultProceduresPercent', label: 'Procedure bill', shown: (g) => g.pediatricsEnabled },
  { key: 'concessionMaxDentalPercent', startKey: 'concessionDefaultDentalPercent', label: 'Dental case', shown: (g) => g.dentistEnabled },
  { key: 'concessionMaxInpatientPercent', startKey: 'concessionDefaultInpatientPercent', label: 'IP bill', shown: (g) => g.inpatientEnabled },
];

/** A percentage box as Settings takes it: 0 to 100, blank as 0. */
const asPercent = (text: string) => Math.min(100, Math.max(0, Number(text) || 0));

/**
 * The waiting-room television.
 *
 * A card of its own rather than part of the Features form above, because it
 * saves to its own endpoint and because what it holds is different in kind: a
 * key, which lets a device with no sign-in at all show this clinic's queue.
 *
 * Admin only, and said on the card rather than discovered as a 403: handing
 * that address out is the owner's decision, not the front desk's. Nobody needs
 * any of this for the ordinary case — reception opens the screen in a second
 * tab from the OPD queue, on the session already signed in there.
 */
function WaitingDisplayCard() {
  const { session } = useAuth();
  const [display, setDisplay] = useState<WaitingDisplaySettings | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  const [confirmNewKey, setConfirmNewKey] = useState(false);
  const [saved, flash] = useSavedFlash();

  const isAdmin = session?.role === 'Admin';

  const load = useCallback(async () => {
    if (!isAdmin) return;
    try {
      setDisplay(await api.get<WaitingDisplaySettings>('/api/settings/waiting-display'));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not read the waiting-room settings.');
    }
  }, [isAdmin]);

  useLoad(load);

  const save = async (enabled: boolean, regenerate = false) => {
    setError(null);
    setCopied(false);
    try {
      setDisplay(await api.post<WaitingDisplaySettings>('/api/settings/waiting-display', { enabled, regenerate }));
      setConfirmNewKey(false);
      flash();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the waiting-room settings.');
    }
  };

  // Built from where this page is, so it is right on a clinic's own domain
  // without anything being configured.
  const url = display?.key ? `${window.location.origin}/tv?key=${display.key}` : '';

  const copy = () => {
    void navigator.clipboard.writeText(url).then(() => setCopied(true)).catch(() => setCopied(false));
  };

  if (!isAdmin) return null;

  return (
    <div className="card settings-form">
      <h2 className="sub-heading">Waiting-room screen</h2>
      <p className="hint">
        The OPD queue on a television: the token being seen now, the next few, and how many are
        waiting. Token number and patient name only — never a phone number, a date of birth or
        anything else from the record, and never who is signed in. Reception opens it from the OPD
        queue (<strong>Waiting-room screen ↗</strong>) in a second tab and drags it onto the
        television; nothing below is needed for that.
      </p>

      {error && <p className="auth-error">{error}</p>}
      {!display ? <p className="hint">Loading…</p> : (
        <>
          <label className="checkbox-label module-toggle">
            <input type="checkbox" checked={display.enabled} onChange={() => void save(!display.enabled)} />
            <span>
              <strong>Let a television show the board without signing in</strong>
              <span className="hint">
                {' '}— for a screen driven by its own stick or smart TV rather than by the reception
                PC. It opens the address below and needs no password. While this is off, that address
                shows nothing and only a signed-in screen works.
              </span>
            </span>
          </label>

          {display.enabled && display.key && (
            <>
              <div className="settings-row">
                <label>Address for the television</label>
                <input readOnly value={url} onFocus={(e) => e.currentTarget.select()} />
                <p className="hint">
                  Anyone with this address sees today&apos;s token board for this clinic — which is
                  what the waiting room already sees — and nothing else. Treat it as a screen, not as
                  a login: it opens no record and takes no password.
                </p>
              </div>

              <div className="settings-actions">
                <button type="button" className="ghost" onClick={copy}>Copy address</button>
                {!confirmNewKey ? (
                  <button type="button" className="ghost" onClick={() => setConfirmNewKey(true)}>
                    New address
                  </button>
                ) : (
                  <>
                    <button type="button" className="danger" onClick={() => void save(true, true)}>
                      Replace it
                    </button>
                    <button type="button" className="ghost" onClick={() => setConfirmNewKey(false)}>Keep it</button>
                    <span className="hint">Every television set up with the old address stops working.</span>
                  </>
                )}
                {copied && <span className="hint">Copied.</span>}
                <SavedNotice shown={saved} />
              </div>
            </>
          )}
        </>
      )}
    </div>
  );
}

function ModulesTab() {
  const { whatsApp } = useSettings();
  const [general, setGeneral] = useState<GeneralSettings | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, flash] = useSavedFlash();

  useEffect(() => {
    void api.get<GeneralSettings>('/api/settings/general').then(setGeneral);
  }, []);

  const toggle = (key: keyof GeneralSettings) => {
    if (!general) return;
    setGeneral({ ...general, [key]: !general[key] });
  };

  const onSave = async (e: FormEvent) => {
    e.preventDefault();
    if (!general) return;
    setError(null);
    try {
      await api.post('/api/settings/general', general);
      // The sidebar decides which modules to show from this same call, and
      // it read it once when the shell mounted. Without this it keeps
      // showing the old set until a full page reload — which nobody does,
      // so switching a module on looked like it had silently failed.
      window.dispatchEvent(new CustomEvent('sivayaanhms:general-settings-changed'));
      flash();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'At least one module must stay on.');
    }
  };

  if (!general) return <p className="hint">Loading…</p>;

  return (
    <form className="card settings-form" onSubmit={onSave}>
      <p className="hint">Switching a module off hides it everywhere - the sidebar, Reports, Patients.</p>
      {MODULE_TOGGLES.map((m) => (
        <label key={m.key} className="checkbox-label module-toggle">
          <input type="checkbox" checked={Boolean(general[m.key])} onChange={() => toggle(m.key)} />
          <span>
            <strong>{m.label}</strong>
            <span className="hint"> — {m.description}</span>
          </span>
        </label>
      ))}

      {general.inpatientEnabled && (
        <fieldset className="ip-rules">
          <legend>In-patient billing</legend>
          <label>Bed days
            <select value={general.ipBedDayRule} onChange={(e) => setGeneral({ ...general, ipBedDayRule: e.target.value as GeneralSettings['ipBedDayRule'] })}>
              <option value="MidnightCount">One day per midnight (same-day stay = 1 day)</option>
              <option value="TwentyFourHours">24-hour blocks from admission time</option>
            </select>
          </label>
          {general.ipBedDayRule === 'TwentyFourHours' && (
            <label>Grace hours
              <input type="number" min="0" max="12" value={general.ipGraceHours}
                     onChange={(e) => setGeneral({ ...general, ipGraceHours: Number(e.target.value) || 0 })} />
            </label>
          )}
          <label className="checkbox-label">
            <input type="checkbox" checked={general.ipAllowDischargeWithDues}
                   onChange={() => setGeneral({ ...general, ipAllowDischargeWithDues: !general.ipAllowDischargeWithDues })} />
            <span>Allow discharge with a balance due <span className="hint">(insurance cases often leave before the insurer pays)</span></span>
          </label>
          <label className="checkbox-label">
            <input type="checkbox" checked={general.ipLinkedBilling}
                   onChange={() => setGeneral({ ...general, ipLinkedBilling: !general.ipLinkedBilling })} />
            <span>
              Counters can charge to the IP bill
              <span className="hint"> (pharmacy, diagnostics, lab and procedure bills for an admitted patient get a
                &ldquo;Charge to IP bill&rdquo; option instead of taking payment; the counter still chooses each time)</span>
            </span>
          </label>
          <p className="hint">A day spent in two beds is charged at the higher rate.</p>
        </fieldset>
      )}

      <fieldset className="ip-rules">
        <legend>WhatsApp</legend>
        {whatsApp && !whatsApp.available && <p className="hint">{whatsApp.reason} These choices are kept and take effect once it is on.</p>}
        <label className="checkbox-label">
          <input type="checkbox" checked={general.whatsAppBills}
                 onChange={() => setGeneral({ ...general, whatsAppBills: !general.whatsAppBills })} />
          <span>Bills on WhatsApp <span className="hint">(a &ldquo;Send on WhatsApp&rdquo; button beside every bill and receipt - pharmacy, OPD, diagnostics, procedures, dental and in-patient)</span></span>
        </label>
        <label className="checkbox-label">
          <input type="checkbox" checked={general.whatsAppPrescriptions}
                 onChange={() => setGeneral({ ...general, whatsAppPrescriptions: !general.whatsAppPrescriptions })} />
          <span>Prescriptions on WhatsApp <span className="hint">(the same beside the prescription print)</span></span>
        </label>
        <label className="checkbox-label">
          <input type="checkbox" checked={general.whatsAppReminders}
                 onChange={() => setGeneral({ ...general, whatsAppReminders: !general.whatsAppReminders })} />
          <span>Reminders on WhatsApp <span className="hint">(appointments, follow-ups and vaccines due, from Reminders in the menu)</span></span>
        </label>
        <label className="checkbox-label">
          <input type="checkbox" checked={general.whatsAppWelcome}
                 onChange={() => setGeneral({ ...general, whatsAppWelcome: !general.whatsAppWelcome })} />
          <span>Welcome on WhatsApp when an appointment is booked <span className="hint">(sent automatically; when this is off, the desk can send it with the &ldquo;WhatsApp welcome&rdquo; button on the day&apos;s list)</span></span>
        </label>
        <p className="hint">Each message is sent to the phone number on the patient&apos;s record, as a PDF for bills and prescriptions.</p>
      </fieldset>

      <fieldset className="ip-rules">
        <legend>Festive decorations</legend>
        <label className="checkbox-label">
          <input type="checkbox" checked={general.festiveDecorations}
                 onChange={() => setGeneral({ ...general, festiveDecorations: !general.festiveDecorations })} />
          <span>Decorate the screens for festivals <span className="hint">(Christmas, Sankranthi and others when Sivayaan schedules them: the festive colours, a greeting and a line of lights in the header and on the waiting-room television, and a picture in empty space at the bottom of a screen - never over anything you use, and nothing printed changes)</span></span>
        </label>
        <p className="hint">Anyone can hide them on their own computer from the search box (Ctrl K) &gt; Hide the festive decorations.</p>
      </fieldset>

      <fieldset className="ip-rules">
        <legend>Concession limits</legend>
        <p className="hint">
          <strong>Limit</strong>: the most concession each bill may carry, as a percentage of that bill. 0 means only an Admin can give one.
          An Admin may always give more. Every concession needs a reason and records who gave it; see Reports &gt; Concessions.
        </p>
        <p className="hint">
          <strong>Starts at</strong>: the concession every new bill of that kind already has filled in, with the reason
          &ldquo;Standard concession&rdquo;. The counter can change it or clear it. 0 fills in nothing. It cannot be more than the limit.
        </p>
        <div className="concession-limits">
          {CONCESSION_LIMITS.filter((c) => c.shown(general)).map((c) => {
            const limit = Number(general[c.key]) || 0;
            const start = Number(general[c.startKey]) || 0;
            return (
              <div key={c.key} className="concession-limit">
                <span>{c.label}</span>
                <label className="percent-input">
                  <span>Limit</span>
                  <input
                    type="number"
                    min={0}
                    max={100}
                    step="0.5"
                    inputMode="decimal"
                    aria-label={`${c.label} limit`}
                    value={limit}
                    onChange={(e) => setGeneral({ ...general, [c.key]: asPercent(e.target.value) })}
                  />
                  <span>%</span>
                </label>
                <label className="percent-input">
                  <span>Starts at</span>
                  <input
                    type="number"
                    min={0}
                    max={100}
                    step="0.5"
                    inputMode="decimal"
                    aria-label={`${c.label} starts at`}
                    value={start}
                    onChange={(e) => setGeneral({ ...general, [c.startKey]: asPercent(e.target.value) })}
                  />
                  <span>%</span>
                </label>
                {start > limit && <span className="hint warn">More than the limit - lower it, or raise the limit.</span>}
              </div>
            );
          })}
        </div>
      </fieldset>

      {error && <p className="auth-error">{error}</p>}

      <div className="settings-actions">
        <button type="submit">Save</button>
        <SavedNotice shown={saved} />
      </div>
    </form>
  );
}
