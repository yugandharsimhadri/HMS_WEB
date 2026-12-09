import { useId } from 'react';
import type { DentalToothCondition } from '../api/types';

/**
 * One tooth, drawn: an upper tooth with its root up and crown down, flipped for the lower jaw
 * so both crowns meet at the bite line. The shape follows the tooth's type - incisor, canine,
 * premolar, molar - and the condition is drawn on it: decay as a dark spot, a filling as a
 * patch, a root canal down the root, a crown as a cap, an implant as a screw, and so on.
 *
 * All on a 30 x 48 grid; the crown is everything below y = 27.5. Colours are the theme's
 * tokens (classes in index.css), so the chart reads the same in light and dark.
 */

type Kind = 'incisor' | 'canine' | 'premolar' | 'molar';

const OUTLINE: Record<Kind, string> = {
  incisor: 'M10.5 3 Q15 0 19.5 3 L21 26 Q23.5 31 23 37 L22 44 Q15 47.5 8 44 L7 37 Q6.5 31 9 26 Z',
  canine: 'M11 2 Q15 -1 19 2 L20.5 26 Q23.5 31 22.5 37 L15 46.5 L7.5 37 Q6.5 31 9.5 26 Z',
  premolar: 'M8.5 4 Q11.5 1 14 4 L15 15 L16 4 Q18.5 1 21.5 4 L22.5 26 Q25.5 31 24.5 38 Q23.5 44.5 19.5 45.5 L15 43.5 L10.5 45.5 Q6.5 44.5 5.5 38 Q4.5 31 7.5 26 Z',
  molar: 'M3.5 6 Q6.5 2 9.5 6 L12 18 L14.5 8 Q15 6 15.5 8 L18 18 L20.5 6 Q23.5 2 26.5 6 L27 26 Q29.5 31 28.5 38 Q27.5 45.5 22.5 45.5 L19 43.5 L15 45.5 L11 43.5 L7.5 45.5 Q2.5 45.5 1.5 38 Q0.5 31 3 26 Z',
};

/** FDI: the second digit is the position from the midline. Milk teeth (51-85) have no
 *  premolars - their 4 and 5 are molars. */
function kindOf(tooth: string): Kind {
  const milk = Number(tooth[0]) >= 5;
  const pos = Number(tooth[1]);
  if (pos <= 2) return 'incisor';
  if (pos === 3) return 'canine';
  if (pos <= 5) return milk ? 'molar' : 'premolar';
  return 'molar';
}

const SCREW_THREADS = [7, 11, 15, 19, 23];

export function ToothShape({ tooth, condition, lower, size = 1 }: {
  tooth: string;
  condition?: DentalToothCondition;
  /** Lower jaw: root down, crown up. */
  lower: boolean;
  /** 1 for permanent teeth; milk teeth are drawn smaller. */
  size?: number;
}) {
  const clip = useId();
  const kind = kindOf(tooth);
  const outline = OUTLINE[kind];
  const missing = condition === 'Missing';

  return (
    <svg
      className="tooth-svg"
      width={30 * size}
      height={48 * size}
      viewBox="0 0 30 48"
      aria-hidden="true"
    >
      <defs>
        <clipPath id={clip}><path d={outline} /></clipPath>
      </defs>
      <g transform={lower ? 'translate(0 48) scale(1 -1)' : undefined}>
        <path className={missing ? 'tooth-body tooth-body-missing' : 'tooth-body'} d={outline} />
        {!missing && <path className="tooth-cej" d="M3 27.5 Q15 31 27 27.5" clipPath={`url(#${clip})`} />}

        {condition === 'Crowned' && (
          <rect className="tooth-fill-crown" x="0" y="27.5" width="30" height="21" clipPath={`url(#${clip})`} />
        )}
        {condition === 'Filled' && <rect className="tooth-fill-filling" x="9.5" y="33" width="11" height="7" rx="2.5" />}
        {condition === 'Decayed' && (
          <>
            <ellipse className="tooth-fill-decay" cx="17.5" cy="37" rx="4" ry="3.3" />
            <ellipse className="tooth-fill-decay" cx="12" cy="34.5" rx="1.8" ry="1.5" />
          </>
        )}
        {condition === 'RootCanalTreated' && (
          <>
            <path className="tooth-line-rct" d="M15 5 L15 31" />
            {kind === 'molar' && <path className="tooth-line-rct thin" d="M7 7 L11 28 M23 7 L19 28" />}
          </>
        )}
        {condition === 'Implant' && (
          <>
            <rect className="tooth-blank" x="0" y="0" width="30" height="27.5" clipPath={`url(#${clip})`} />
            <rect className="tooth-fill-implant" x="11" y="4" width="8" height="23" rx="2" />
            {SCREW_THREADS.map((y) => <path key={y} className="tooth-thread" d={`M10 ${y} L20 ${y - 1.5}`} />)}
            <rect className="tooth-fill-implant-crown" x="0" y="27.5" width="30" height="21" clipPath={`url(#${clip})`} />
          </>
        )}
        {condition === 'Fractured' && <path className="tooth-line-fracture" d="M6 31 L12 36 L16 32 L21 39 L25 35" />}
        {condition === 'ToBeExtracted' && <path className="tooth-line-extract" d="M4 8 L26 42 M26 8 L4 42" />}
        {condition === 'Watch' && <path className="tooth-line-watch" d={outline} />}
      </g>
    </svg>
  );
}
