import type { RefObject } from 'react';
import type { FestiveKind } from '../api/types';
import { FestiveScene, FestiveStrip } from './FestiveArt';
import { sceneHeight, useSpareSpace } from './festive';

/*
 * Where the festive drawings may go. Two rules, from the person who asked for them: never over
 * anything a screen does, and never take room from it.
 *
 *  - The strip lies inside the header's own bottom padding (the header is 48px, its controls
 *    32px), so the header keeps its height and nothing moves.
 *  - The scene is drawn only in empty space under a screen's content, measured as the content
 *    changes (useSpareSpace), and positioned out of the flow, so it can never push or shrink
 *    anything. No empty space, no scene.
 */

/** The lights or thoranam along the bottom edge of a header that is `position`ed. */
export function FestiveHeaderStrip({ kind }: { kind: FestiveKind | null }) {
  if (!kind) return null;
  return (
    <div className="festive-strip" data-festive-decor="">
      <FestiveStrip kind={kind} />
    </div>
  );
}

/** One line of greeting for a header: shrinks first and hides on narrow screens, before the
 *  search box or a button would lose any room. */
export function FestiveGreeting({ kind, text, local }: { kind: FestiveKind | null; text: string; local?: string | null }) {
  if (!kind || !text) return null;
  return (
    <span className="festive-greeting" title={local ? `${text} · ${local}` : text}>
      {text}{local ? <span className="festive-greeting-local"> · {local}</span> : null}
    </span>
  );
}

/**
 * The scene, in the empty space below the content of `content`. It is placed inside `frame`'s
 * bottom edge - an element that is `position: relative` and ends where `content` ends - and
 * comes before the content in the document, so anything positioned inside the screen (a
 * dropdown, a menu) still draws above it.
 */
export function FestiveSpareScene({ kind, content }: { kind: FestiveKind | null; content: RefObject<HTMLElement | null> }) {
  const spare = useSpareSpace(content, kind !== null);
  const height = sceneHeight(spare);
  if (!kind || height === 0) return null;
  return (
    <div className="festive-spare" data-festive-decor="" style={{ height }}>
      <FestiveScene kind={kind} />
    </div>
  );
}
