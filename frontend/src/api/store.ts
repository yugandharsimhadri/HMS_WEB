/**
 * The lists a screen only needs read once in a while - doctors, tests, packages, procedures,
 * the clinic's settings - remembered for a couple of minutes, so that opening a screen again
 * does not ask the server for them again.
 *
 * Only `api.remembered` (client.ts) reads through here. Anything that changes while the clinic
 * works - the queue, bills, stock, beds, results, a patient - is asked for every time.
 *
 * Three things keep it honest:
 *  - it is emptied when somebody signs in or out;
 *  - saving anything empties it, unless the save is one of the day's own transactions
 *    (TRANSACTIONS below), which change no list. A new kind of save is therefore safe by
 *    default: at worst it costs a list being read again;
 *  - what another desk changed is picked up within REMEMBER_FOR.
 */
const REMEMBER_FOR = 2 * 60_000;

interface Entry { answer: Promise<unknown>; askedAt: number }

let remembered = new Map<string, Entry>();

/** The answer for this path, from memory if it is recent, else from `ask`. Two screens asking
 *  at the same moment share one request. A failure is never remembered. Whoever is given the
 *  answer shares it with everybody else: copy it before changing it. */
export function remember<T>(path: string, ask: () => Promise<T>): Promise<T> {
  const known = remembered.get(path);
  if (known && Date.now() - known.askedAt < REMEMBER_FOR) return known.answer as Promise<T>;

  const answer = ask();
  const entry: Entry = { answer, askedAt: Date.now() };
  const into = remembered;
  into.set(path, entry);
  answer.catch(() => { if (into.get(path) === entry) into.delete(path); });
  return answer;
}

/** Saves made all day long, none of which touches a remembered list. */
const TRANSACTIONS = [
  /^\/api\/(patients|visits|appointments|whatsapp|gynecology)(\/|\?|$)/,
  /^\/api\/pharmacy\/sales(\/|\?|$)/,
  /^\/api\/diagnostics\/bills(\/|\?|$)/,
  /^\/api\/lab\/orders(\/|\?|$)/,
  /^\/api\/pediatrics\/(bills|patients)(\/|\?|$)/,
  /^\/api\/dentist\/(cases|patients|plans|lab-work|lab-tests|xrays)(\/|\?|$)/,
  /^\/api\/inpatient\/admissions(\/|\?|$)/,
];

/** Called after every save, whether it worked or not: one that timed out may have gone through. */
export function forgetAfterSaving(path: string): void {
  if (!TRANSACTIONS.some((t) => t.test(path))) forgetEverything();
}

/** A new map rather than an emptied one: a read still on its way answers whoever asked for it,
 *  but what it brings back - perhaps read before the save - is not kept for anybody else. */
export function forgetEverything(): void {
  remembered = new Map();
}
