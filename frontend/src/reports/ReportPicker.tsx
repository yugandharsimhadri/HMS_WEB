import { useMemo, useState } from 'react';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import type { ReportEntry, ReportGroup } from './catalogue';

/**
 * The list of reports, on the screen rather than in the menu.
 *
 * The menu carries the same list, but only while it is showing names - in the
 * icon rail there is no room for a tree, and somebody working from a 1366×768
 * counter machine keeps the menu collapsed all day. This is how they still get
 * to a report, and it is also the answer to "what reports do we have?", which
 * a strip of twenty-four tabs never was.
 *
 * Typing filters on both the name and the line under it, so "stock" finds
 * Stock register and Low stock, and "inspector" finds Schedule H1.
 */
export function ReportPicker({
  groups, currentId, onPick, onClose,
}: {
  groups: ReportGroup[];
  currentId: string;
  onPick: (report: ReportEntry) => void;
  onClose: () => void;
}) {
  const ref = useModalBehaviour(onClose);
  const [term, setTerm] = useState('');

  const needle = term.trim().toLowerCase();
  const shown = useMemo(() => {
    if (!needle) return groups;
    return groups
      .map((g) => ({
        ...g,
        reports: g.reports.filter(
          (r) => r.label.toLowerCase().includes(needle) || r.about.toLowerCase().includes(needle),
        ),
      }))
      .filter((g) => g.reports.length > 0);
  }, [groups, needle]);

  const count = shown.reduce((n, g) => n + g.reports.length, 0);

  return (
    <div className="overlay" onMouseDown={onClose}>
      <div className="overlay-card report-picker" ref={ref} onMouseDown={(e) => e.stopPropagation()}>
        <div className="overlay-head">
          <h2>Reports</h2>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>

        <div className="overlay-body">
          <div className="settings-row">
            <label htmlFor="report-find">Find a report</label>
            <input
              id="report-find"
              type="search"
              autoFocus
              value={term}
              placeholder="Name, or what it is for"
              onChange={(e) => setTerm(e.target.value)}
            />
          </div>

          {count === 0 && (
            <p className="hint">Nothing matches “{term.trim()}”.</p>
          )}

          {shown.map((group) => (
            <div key={group.key} className="report-group">
              <h3>{group.label}</h3>
              {group.reports.map((report) => (
                <button
                  key={report.id}
                  type="button"
                  className={report.id === currentId ? 'report-choice current' : 'report-choice'}
                  aria-current={report.id === currentId ? 'page' : undefined}
                  onClick={() => onPick(report)}
                >
                  <span className="report-choice-name">{report.label}</span>
                  <span className="report-choice-about">{report.about}</span>
                </button>
              ))}
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
