/**
 * Puts a ready or suggested summary into a test's summary box without ever
 * losing what is typed there: an empty box takes it, anything else keeps its
 * text and gains the new line below. Two ready summaries can be combined that
 * way ("Microcytic hypochromic blood picture." + "Thrombocytopenia.").
 *
 * `replacing` is the last suggestion put in. If it is still there word for
 * word, the new suggestion takes its place - pressing Suggest again after
 * correcting a result must not leave the old finding beside the new one.
 */
export function addToSummary(current: string, text: string, replacing?: string): string {
  const now = current.trim();
  if (now === '') return text;
  if (replacing && now.includes(replacing)) return now.replace(replacing, () => text);
  return now.includes(text) ? now : `${now}\n${text}`;
}
