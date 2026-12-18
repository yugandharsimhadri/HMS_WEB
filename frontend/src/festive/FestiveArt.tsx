import { useId } from 'react';
import type { FestiveKind } from '../api/types';

/*
 * The festive drawings: a thin strip (lights, or a mango-leaf thoranam) and a scene for spare
 * space at the bottom of a screen. Pure decoration - aria-hidden, no pointer events - and every
 * colour is a --c-fest-* token from index.css, so dark mode and the rule against hard-coded
 * colours both hold. Where each one may go, and when, is FestiveDecor's business, not theirs.
 */

/** A row of coloured lights or a thoranam, repeated across whatever width it is given. 8 units
 *  tall; the caller decides the height. */
export function FestiveStrip({ kind }: { kind: FestiveKind }) {
  const id = useId().replace(/:/g, '');
  return (
    <svg className="festive-strip-art" aria-hidden="true" focusable="false" preserveAspectRatio="xMinYMin slice" viewBox="0 0 600 8">
      <defs>
        {kind === 'Christmas' ? (
          <pattern id={`fs-${id}`} width="150" height="8" patternUnits="userSpaceOnUse">
            <path d="M0 1 Q15 3.4 30 1 T60 1 T90 1 T120 1 T150 1" fill="none" stroke="var(--c-fest-wire)" strokeWidth="0.7" />
            {[
              [15, 'var(--c-fest-bulb-red)'], [45, 'var(--c-fest-bulb-gold)'], [75, 'var(--c-fest-bulb-green)'],
              [105, 'var(--c-fest-bulb-blue)'], [135, 'var(--c-fest-bulb-pink)'],
            ].map(([x, colour], i) => (
              <g key={x}>
                <rect x={Number(x) - 0.9} y="1.6" width="1.8" height="1.4" fill="var(--c-fest-wire)" />
                <ellipse className={`festive-bulb festive-bulb-${i}`} cx={x} cy="5.1" rx="1.9" ry="2.6" fill={String(colour)} />
              </g>
            ))}
          </pattern>
        ) : (
          <pattern id={`fs-${id}`} width="56" height="8" patternUnits="userSpaceOnUse">
            <line x1="0" y1="0.8" x2="56" y2="0.8" stroke="var(--c-fest-string)" strokeWidth="1" />
            <path d="M7 1 Q4 4.5 7 8 Q10 4.5 7 1Z" fill="var(--c-fest-leaf)" />
            <circle cx="21" cy="2.6" r="2.3" fill="var(--c-fest-flower)" />
            <circle cx="21" cy="2.6" r="0.9" fill="var(--c-fest-cloth)" />
            <path d="M35 1 Q32.5 4 35 7 Q37.5 4 35 1Z" fill="var(--c-fest-leaf-light)" />
            <circle cx="49" cy="2.6" r="2.1" fill="var(--c-fest-turmeric)" />
          </pattern>
        )}
      </defs>
      <rect width="600" height="8" fill={`url(#fs-${id})`} />
    </svg>
  );
}

/** The scene for the empty space under a screen: ground across the full width, and two groups
 *  standing on it, one at each end, so the middle stays quiet. */
export function FestiveScene({ kind }: { kind: FestiveKind }) {
  return (
    <div className={`festive-scene festive-scene-${kind.toLowerCase()}`} aria-hidden="true">
      <div className="festive-ground" />
      {kind === 'Christmas' ? <ChristmasLeft /> : <SankranthiLeft />}
      {kind === 'Christmas' ? <ChristmasRight /> : <SankranthiRight />}
    </div>
  );
}

function ChristmasLeft() {
  return (
    <svg className="festive-group" viewBox="28 382 307 120" focusable="false">
      <g fill="var(--c-fest-snow)" stroke="var(--c-fest-snow-line)" strokeWidth="0.5">
        <circle cx="120" cy="398" r="2" /><circle cx="190" cy="404" r="2.5" /><circle cx="250" cy="424" r="2" /><circle cx="232" cy="452" r="2" />
      </g>
      <polygon points="70,404 40,452 100,452" fill="var(--c-fest-pine)" />
      <polygon points="70,426 32,482 108,482" fill="var(--c-fest-pine-deep)" />
      <rect x="64" y="482" width="12" height="14" fill="var(--c-fest-trunk)" />
      <polygon className="festive-star" points="70,392 72.5,398 79,398 74,402 76,408 70,404 64,408 66,402 61,398 67.5,398" fill="var(--c-fest-gold)" />
      <circle className="festive-bulb festive-bulb-0" cx="60" cy="440" r="3.5" fill="var(--c-fest-bulb-red)" />
      <circle className="festive-bulb festive-bulb-1" cx="82" cy="446" r="3.5" fill="var(--c-fest-bulb-gold)" />
      <circle className="festive-bulb festive-bulb-3" cx="66" cy="464" r="3.5" fill="var(--c-fest-bulb-blue)" />
      <circle className="festive-bulb festive-bulb-2" cx="90" cy="472" r="3.5" fill="var(--c-fest-bulb-red)" />
      <circle cx="48" cy="472" r="3.5" fill="var(--c-fest-snow)" />
      <circle className="festive-bulb festive-bulb-4" cx="74" cy="430" r="3" fill="var(--c-fest-bulb-pink)" />
      <polygon points="136,430 114,464 158,464" fill="var(--c-fest-pine)" />
      <polygon points="136,448 108,490 164,490" fill="var(--c-fest-pine-deep)" />
      <rect x="131" y="490" width="10" height="8" fill="var(--c-fest-trunk)" />
      <circle cx="128" cy="458" r="3" fill="var(--c-fest-bulb-gold)" /><circle cx="146" cy="470" r="3" fill="var(--c-fest-bulb-red)" />
      <circle cx="124" cy="480" r="3" fill="var(--c-fest-snow)" /><circle cx="150" cy="484" r="3" fill="var(--c-fest-bulb-blue)" />
      <rect x="176" y="470" width="34" height="28" fill="var(--c-fest-red)" />
      <rect x="190" y="470" width="6" height="28" fill="var(--c-fest-snow)" /><rect x="176" y="481" width="34" height="6" fill="var(--c-fest-snow)" />
      <ellipse cx="188" cy="467" rx="5" ry="3.5" fill="var(--c-fest-snow)" /><ellipse cx="198" cy="467" rx="5" ry="3.5" fill="var(--c-fest-snow)" />
      <rect x="214" y="478" width="26" height="20" fill="var(--c-fest-snow)" stroke="var(--c-fest-red)" />
      <rect x="224" y="478" width="5" height="20" fill="var(--c-fest-red)" />
      <rect x="244" y="484" width="24" height="14" fill="var(--c-fest-pine)" /><rect x="254" y="484" width="4" height="14" fill="var(--c-fest-gold)" />
      <circle cx="312" cy="476" r="21" fill="var(--c-fest-snow)" stroke="var(--c-fest-snow-line)" />
      <circle cx="312" cy="443" r="14" fill="var(--c-fest-snow)" stroke="var(--c-fest-snow-line)" />
      <rect x="300" y="424" width="24" height="5" fill="var(--c-fest-ink)" /><rect x="304" y="410" width="16" height="15" fill="var(--c-fest-ink)" />
      <rect x="304" y="420" width="16" height="3" fill="var(--c-fest-red)" />
      <circle cx="307" cy="440" r="1.6" fill="var(--c-fest-ink)" /><circle cx="317" cy="440" r="1.6" fill="var(--c-fest-ink)" />
      <polygon points="312,444 324,447 312,448" fill="var(--c-fest-carrot)" />
      <rect x="298" y="454" width="28" height="6" rx="3" fill="var(--c-fest-red)" /><rect x="316" y="456" width="6" height="14" fill="var(--c-fest-red)" />
      <circle cx="312" cy="470" r="2" fill="var(--c-fest-ink)" /><circle cx="312" cy="480" r="2" fill="var(--c-fest-ink)" />
    </svg>
  );
}

function ChristmasRight() {
  return (
    <svg className="festive-group" viewBox="396 382 272 120" focusable="false">
      <g fill="var(--c-fest-snow)" stroke="var(--c-fest-snow-line)" strokeWidth="0.5">
        <circle cx="420" cy="396" r="2" /><circle cx="560" cy="440" r="2" /><circle cx="604" cy="430" r="2.5" /><circle cx="660" cy="404" r="2" />
      </g>
      <ellipse cx="420" cy="482" rx="20" ry="18" fill="var(--c-fest-sack)" />
      <rect x="414" y="460" width="12" height="6" rx="2" fill="var(--c-fest-sack-tie)" />
      <rect x="452" y="488" width="16" height="10" rx="3" fill="var(--c-fest-ink)" /><rect x="474" y="488" width="16" height="10" rx="3" fill="var(--c-fest-ink)" />
      <ellipse cx="471" cy="462" rx="26" ry="30" fill="var(--c-fest-santa)" />
      <rect x="445" y="482" width="52" height="8" rx="4" fill="var(--c-fest-snow)" />
      <rect x="468" y="434" width="6" height="48" fill="var(--c-fest-snow)" />
      <rect x="445" y="460" width="52" height="7" fill="var(--c-fest-ink)" />
      <rect x="465" y="459" width="12" height="9" fill="none" stroke="var(--c-fest-bulb-gold)" strokeWidth="2" />
      <path d="M448 450 Q434 466 432 478" fill="none" stroke="var(--c-fest-santa)" strokeWidth="11" strokeLinecap="round" />
      <circle cx="432" cy="482" r="6" fill="var(--c-fest-ink)" />
      <g className="festive-wave">
        <path d="M494 448 Q512 430 516 412" fill="none" stroke="var(--c-fest-santa)" strokeWidth="11" strokeLinecap="round" />
        <circle cx="516" cy="407" r="6" fill="var(--c-fest-ink)" />
      </g>
      <circle cx="471" cy="420" r="13" fill="var(--c-fest-skin)" />
      <path d="M456 418 Q458 446 471 450 Q484 446 486 418 Q471 430 456 418 Z" fill="var(--c-fest-snow)" stroke="var(--c-fest-beard-line)" />
      <ellipse cx="466" cy="425" rx="6" ry="3" fill="var(--c-fest-snow)" /><ellipse cx="476" cy="425" rx="6" ry="3" fill="var(--c-fest-snow)" />
      <circle cx="471" cy="421" r="2.5" fill="var(--c-fest-cheek)" />
      <circle cx="466" cy="415" r="1.5" fill="var(--c-fest-ink)" /><circle cx="476" cy="415" r="1.5" fill="var(--c-fest-ink)" />
      <polygon points="457,410 485,410 498,396 474,388" fill="var(--c-fest-santa)" />
      <rect x="455" y="405" width="32" height="8" rx="4" fill="var(--c-fest-snow)" />
      <circle cx="500" cy="396" r="5" fill="var(--c-fest-snow)" />
      <rect x="530" y="392" width="74" height="24" rx="10" fill="var(--c-fest-snow)" stroke="var(--c-fest-snow-line)" />
      <text x="567" y="408" textAnchor="middle" fontSize="12" fill="var(--c-fest-red)">Ho ho ho</text>
      <rect x="592" y="478" width="5" height="18" fill="var(--c-fest-deer-leg)" /><rect x="602" y="480" width="5" height="16" fill="var(--c-fest-deer-leg)" />
      <rect x="618" y="480" width="5" height="16" fill="var(--c-fest-deer-leg)" /><rect x="628" y="478" width="5" height="18" fill="var(--c-fest-deer-leg)" />
      <ellipse cx="612" cy="472" rx="26" ry="13" fill="var(--c-fest-deer)" />
      <path d="M630 466 L640 444" stroke="var(--c-fest-deer)" strokeWidth="9" strokeLinecap="round" fill="none" />
      <ellipse cx="646" cy="440" rx="11" ry="8" fill="var(--c-fest-deer)" />
      <path d="M640 433 Q634 420 628 418 M636 426 L630 428 M648 432 Q652 418 660 414 M652 424 L658 426" fill="none" stroke="var(--c-fest-antler)" strokeWidth="2" strokeLinecap="round" />
      <circle className="festive-nose" cx="657" cy="442" r="4" fill="var(--c-fest-bulb-red)" />
      <circle cx="645" cy="437" r="1.5" fill="var(--c-fest-ink)" />
      <rect x="628" y="452" width="16" height="4" rx="2" fill="var(--c-fest-red)" />
      <circle cx="636" cy="459" r="3" fill="var(--c-fest-bulb-gold)" />
    </svg>
  );
}

function SankranthiLeft() {
  return (
    <svg className="festive-group" viewBox="6 380 336 124" focusable="false">
      <rect x="30" y="398" width="7" height="104" fill="var(--c-fest-cane)" />
      <rect x="50" y="390" width="7" height="112" fill="var(--c-fest-cane-purple)" />
      <rect x="70" y="404" width="7" height="98" fill="var(--c-fest-cane)" />
      <g stroke="var(--c-fest-cane-node)" strokeWidth="1.5">
        <line x1="30" y1="420" x2="37" y2="420" /><line x1="30" y1="440" x2="37" y2="440" /><line x1="30" y1="460" x2="37" y2="460" /><line x1="30" y1="480" x2="37" y2="480" />
        <line x1="70" y1="426" x2="77" y2="426" /><line x1="70" y1="446" x2="77" y2="446" /><line x1="70" y1="466" x2="77" y2="466" /><line x1="70" y1="486" x2="77" y2="486" />
      </g>
      <g stroke="var(--c-fest-cane-purple-node)" strokeWidth="1.5">
        <line x1="50" y1="412" x2="57" y2="412" /><line x1="50" y1="432" x2="57" y2="432" /><line x1="50" y1="452" x2="57" y2="452" />
        <line x1="50" y1="472" x2="57" y2="472" /><line x1="50" y1="492" x2="57" y2="492" />
      </g>
      <g fill="none" stroke="var(--c-fest-cane-leaf)" strokeWidth="3" strokeLinecap="round">
        <path d="M33 398 Q18 392 10 404" /><path d="M33 398 Q42 386 44 396" /><path d="M53 390 Q40 380 30 386" />
        <path d="M53 390 Q68 381 78 390" /><path d="M73 404 Q86 394 98 404" /><path d="M73 404 Q66 392 60 398" />
      </g>
      <g fill="none" stroke="var(--c-fest-kolam)" strokeWidth="1.6">
        <ellipse cx="180" cy="490" rx="30" ry="9" /><ellipse cx="180" cy="490" rx="10" ry="13" />
        <path d="M150 490 Q180 472 210 490 Q180 508 150 490" />
      </g>
      <g fill="var(--c-fest-kolam)">
        <circle cx="144" cy="482" r="1.8" /><circle cx="144" cy="498" r="1.8" /><circle cx="216" cy="482" r="1.8" /><circle cx="216" cy="498" r="1.8" />
        <circle cx="180" cy="490" r="2.2" /><circle cx="162" cy="490" r="1.6" /><circle cx="198" cy="490" r="1.6" />
      </g>
      <ellipse cx="282" cy="498" rx="10" ry="6" fill="var(--c-fest-stone)" /><ellipse cx="318" cy="498" rx="10" ry="6" fill="var(--c-fest-stone)" />
      <path className="festive-flame" d="M290 498 Q294 482 300 492 Q304 476 310 498 Z" fill="var(--c-fest-flame)" />
      <path d="M294 498 Q298 488 300 494 Q303 486 306 498 Z" fill="var(--c-fest-turmeric)" />
      <ellipse cx="300" cy="464" rx="34" ry="28" fill="var(--c-fest-clay)" />
      <path d="M268 460 Q284 452 300 460 T332 460" fill="none" stroke="var(--c-fest-kolam)" strokeWidth="1.6" />
      <g fill="var(--c-fest-kolam)"><circle cx="284" cy="472" r="1.6" /><circle cx="300" cy="476" r="1.6" /><circle cx="316" cy="472" r="1.6" /></g>
      <rect x="286" y="430" width="28" height="10" fill="var(--c-fest-clay-neck)" />
      <ellipse cx="300" cy="430" rx="19" ry="5" fill="var(--c-fest-clay-deep)" />
      <path d="M282 430 Q284 414 300 418 Q316 412 318 430 Q322 444 315 446 Q313 436 307 435 L293 435 Q287 436 285 447 Q278 442 282 430 Z" fill="var(--c-fest-kolam)" stroke="var(--c-fest-foam-line)" />
      <g className="festive-steam" fill="none" stroke="var(--c-fest-steam)" strokeWidth="1.6" strokeLinecap="round">
        <path d="M294 410 Q290 402 295 396 Q300 390 296 384" /><path d="M306 410 Q310 402 305 396 Q300 390 304 384" />
      </g>
      <g fill="none" stroke="var(--c-fest-leaf)" strokeWidth="3" strokeLinecap="round">
        <path d="M286 436 Q270 426 262 432" /><path d="M286 436 Q274 444 264 442" />
        <path d="M314 436 Q330 426 338 432" /><path d="M314 436 Q326 444 336 442" />
      </g>
    </svg>
  );
}

function SankranthiRight() {
  return (
    <svg className="festive-group" viewBox="410 380 268 124" focusable="false">
      <g stroke="var(--c-fest-sun)" strokeWidth="2" strokeLinecap="round">
        <line x1="440" y1="380" x2="440" y2="384" /><line x1="424" y1="396" x2="428" y2="396" /><line x1="452" y1="396" x2="456" y2="396" />
        <line x1="429" y1="385" x2="432" y2="388" /><line x1="451" y1="385" x2="448" y2="388" />
      </g>
      <circle cx="440" cy="396" r="10" fill="var(--c-fest-sun)" />
      <path d="M425 452 Q475 404 525 452 Z" fill="var(--c-fest-thatch)" stroke="var(--c-fest-wood)" strokeWidth="1.5" />
      <g stroke="var(--c-fest-thatch-line)" strokeWidth="1">
        <line x1="445" y1="452" x2="452" y2="432" /><line x1="465" y1="452" x2="468" y2="425" /><line x1="485" y1="452" x2="484" y2="425" /><line x1="505" y1="452" x2="499" y2="432" />
      </g>
      <rect x="420" y="452" width="112" height="14" fill="var(--c-fest-wood)" />
      <rect x="420" y="452" width="112" height="3" fill="var(--c-fest-cloth)" />
      <g stroke="var(--c-fest-wood-dark)" strokeWidth="2">
        <line x1="472" y1="470" x2="472" y2="502" /><line x1="452" y1="490" x2="492" y2="490" />
        <line x1="458" y1="476" x2="486" y2="504" /><line x1="486" y1="476" x2="458" y2="504" />
      </g>
      <circle cx="472" cy="490" r="20" fill="none" stroke="var(--c-fest-wood-dark)" strokeWidth="4" />
      <circle cx="472" cy="490" r="4" fill="var(--c-fest-wood-dark)" />
      <line x1="532" y1="460" x2="584" y2="448" stroke="var(--c-fest-wood-dark)" strokeWidth="4" strokeLinecap="round" />
      <g transform="translate(-18 -6)">
        <rect x="585" y="472" width="7" height="24" fill="var(--c-fest-bull-back-leg)" /><rect x="598" y="474" width="7" height="22" fill="var(--c-fest-bull-back-leg)" />
        <rect x="622" y="474" width="7" height="22" fill="var(--c-fest-bull-back-leg)" /><rect x="635" y="472" width="7" height="24" fill="var(--c-fest-bull-back-leg)" />
        <ellipse cx="612" cy="462" rx="34" ry="17" fill="var(--c-fest-bull-back)" />
        <ellipse cx="590" cy="447" rx="10" ry="8" fill="var(--c-fest-bull-back)" />
        <ellipse cx="650" cy="447" rx="12" ry="9" fill="var(--c-fest-bull-back)" />
        <path d="M646 440 Q638 424 646 416" fill="none" stroke="var(--c-fest-horn-c)" strokeWidth="4" strokeLinecap="round" />
        <path d="M655 440 Q664 424 672 422" fill="none" stroke="var(--c-fest-turmeric)" strokeWidth="4" strokeLinecap="round" />
      </g>
      <rect x="585" y="474" width="7" height="24" fill="var(--c-fest-bull-leg)" /><rect x="598" y="476" width="7" height="22" fill="var(--c-fest-bull-leg)" />
      <rect x="622" y="476" width="7" height="22" fill="var(--c-fest-bull-leg)" /><rect x="635" y="474" width="7" height="24" fill="var(--c-fest-bull-leg)" />
      <g fill="var(--c-fest-hoof)">
        <rect x="585" y="495" width="7" height="3" /><rect x="598" y="495" width="7" height="3" /><rect x="622" y="495" width="7" height="3" /><rect x="635" y="495" width="7" height="3" />
      </g>
      <path d="M578 462 Q568 470 570 484" fill="none" stroke="var(--c-fest-bull-line)" strokeWidth="2" />
      <ellipse cx="612" cy="464" rx="34" ry="17" fill="var(--c-fest-bull)" stroke="var(--c-fest-bull-line)" />
      <ellipse cx="590" cy="449" rx="10" ry="8" fill="var(--c-fest-bull)" stroke="var(--c-fest-bull-line)" />
      <rect x="598" y="450" width="30" height="20" rx="4" fill="var(--c-fest-cloth)" stroke="var(--c-fest-turmeric)" strokeWidth="2" />
      <g fill="var(--c-fest-turmeric)"><circle cx="606" cy="460" r="1.8" /><circle cx="613" cy="460" r="1.8" /><circle cx="620" cy="460" r="1.8" /></g>
      <path d="M636 460 L644 452" stroke="var(--c-fest-bull)" strokeWidth="12" strokeLinecap="round" fill="none" />
      <ellipse cx="650" cy="449" rx="12" ry="9" fill="var(--c-fest-bull)" stroke="var(--c-fest-bull-line)" />
      <ellipse cx="660" cy="453" rx="6" ry="5" fill="var(--c-fest-snout)" />
      <circle cx="649" cy="446" r="1.6" fill="var(--c-fest-ink)" />
      <path d="M646 442 Q638 426 646 418" fill="none" stroke="var(--c-fest-horn-a)" strokeWidth="4" strokeLinecap="round" />
      <path d="M655 442 Q664 426 672 424" fill="none" stroke="var(--c-fest-horn-b)" strokeWidth="4" strokeLinecap="round" />
      <g fill="var(--c-fest-flower)"><circle cx="638" cy="458" r="3" /><circle cx="643" cy="462" r="3" /><circle cx="634" cy="463" r="3" /></g>
      <circle className="festive-bell" cx="641" cy="469" r="3" fill="var(--c-fest-turmeric)" stroke="var(--c-fest-bell-line)" />
    </svg>
  );
}
