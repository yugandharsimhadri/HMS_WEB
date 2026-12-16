import { useState } from 'react';
import { ApiError } from '../api/client';

/** The state every master editor has: what went wrong, and whether a save is on its way.
 *  Goes with MasterEditorDialog. */
export function useMasterEditor() {
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  /** Runs a save. It stays busy when that works, since the window is then closing; when it
   *  does not, the server's own sentence is shown, or `failed` where it gave none. */
  const run = async (work: () => Promise<void>, failed: string) => {
    setError(null);
    setBusy(true);
    try {
      await work();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : failed);
      setBusy(false);
    }
  };

  return { error, setError, busy, run };
}
