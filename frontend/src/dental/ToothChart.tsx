import { useState } from 'react';
import type { DentalToothCondition } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import {
  ADULT_LOWER, ADULT_UPPER, MILK_LOWER, MILK_UPPER, CONDITIONS,
  conditionLabel, conditionShort, formatTeeth, parseTeeth, badTeeth,
} from './teeth';

/**
 * The mouth as FDI numbers: upper jaw above lower, the patient's right on the left. Each
 * tooth is a button; a tooth with a condition carries its colour and short mark. Used both
 * for the chart itself and to pick the teeth for a case, a plan line, lab work or an X-ray.
 */
export function ToothChart({ marks = {}, selected = [], onTooth, milk }: {
  marks?: Record<string, DentalToothCondition>;
  selected?: string[];
  onTooth: (tooth: string) => void;
  /** Show the milk teeth rows. */
  milk: boolean;
}) {
  const row = (teeth: string[], jaw: 'upper' | 'lower') => (
    <div className={`tooth-row ${jaw}`}>
      {teeth.map((t, i) => {
        const mark = marks[t];
        const half = teeth.length / 2;
        return (
          <button
            key={t}
            type="button"
            className={[
              'tooth',
              mark ? `tooth-${mark}` : '',
              selected.includes(t) ? 'tooth-picked' : '',
              i === half ? 'tooth-mid' : '',
            ].filter(Boolean).join(' ')}
            title={mark ? `${t} · ${conditionLabel(mark)}` : t}
            aria-pressed={selected.includes(t)}
            onClick={() => onTooth(t)}
          >
            <span className="tooth-no">{t}</span>
            {mark && <span className="tooth-mark">{conditionShort(mark)}</span>}
          </button>
        );
      })}
    </div>
  );

  return (
    <div className="tooth-chart">
      <div className="tooth-side"><span>Right</span><span>Left</span></div>
      {row(ADULT_UPPER, 'upper')}
      {milk && row(MILK_UPPER, 'upper')}
      <div className="tooth-bite" />
      {milk && row(MILK_LOWER, 'lower')}
      {row(ADULT_LOWER, 'lower')}
    </div>
  );
}

/** What the colours mean, under a chart. */
export function ToothLegend() {
  return (
    <div className="tooth-legend">
      {CONDITIONS.map((c) => (
        <span key={c.value} className={`tooth-key tooth-${c.value}`}>
          <b>{c.short}</b> {c.label}
        </span>
      ))}
    </div>
  );
}

/**
 * A teeth box: type "36, 37" or pick them on the chart. Holds the text as typed; a number
 * that is not a tooth is pointed out under the box rather than silently dropped.
 */
export function TeethField({ value, onChange, disabled, marks, id }: {
  value: string;
  onChange: (value: string) => void;
  disabled?: boolean;
  marks?: Record<string, DentalToothCondition>;
  id?: string;
}) {
  const [picking, setPicking] = useState(false);
  const wrong = badTeeth(value);
  return (
    <>
      <div className="teeth-field">
        <input
          id={id}
          value={value}
          disabled={disabled}
          onChange={(e) => onChange(e.target.value)}
          placeholder="e.g. 36, 37"
        />
        <button type="button" className="ghost" disabled={disabled} onClick={() => setPicking(true)}>Chart…</button>
      </div>
      {wrong.length > 0 && <p className="hint warn">Not a tooth: {wrong.join(', ')} (FDI: 11-48, milk 51-85).</p>}
      {picking && (
        <TeethPickerDialog
          initial={parseTeeth(value)}
          marks={marks}
          onDone={(teeth) => { onChange(formatTeeth(teeth)); setPicking(false); }}
          onClose={() => setPicking(false)}
        />
      )}
    </>
  );
}

function TeethPickerDialog({ initial, marks, onDone, onClose }: {
  initial: string[];
  marks?: Record<string, DentalToothCondition>;
  onDone: (teeth: string[]) => void;
  onClose: () => void;
}) {
  const [teeth, setTeeth] = useState(initial);
  const [milk, setMilk] = useState(initial.some((t) => Number(t[0]) >= 5));
  const cardRef = useModalBehaviour(onClose);
  const toggle = (t: string) => setTeeth((list) => (list.includes(t) ? list.filter((x) => x !== t) : [...list, t]));

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Pick teeth">
      <div className="overlay-card wide" ref={cardRef}>
        <div className="overlay-head"><h2>Pick the teeth</h2></div>
        <div className="overlay-body">
          <ToothChart marks={marks} selected={teeth} onTooth={toggle} milk={milk} />
          <label className="checkbox-label">
            <input type="checkbox" checked={milk} onChange={() => setMilk(!milk)} />
            <span>Show milk teeth</span>
          </label>
          <p className="hint">{teeth.length > 0 ? `Picked: ${formatTeeth(teeth)}` : 'Click the teeth - click again to leave one out.'}</p>
        </div>
        <div className="overlay-actions">
          <button type="button" onClick={() => onDone(teeth)}>Done</button>
          <button type="button" className="ghost" onClick={() => setTeeth([])}>Clear</button>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>
      </div>
    </div>
  );
}
