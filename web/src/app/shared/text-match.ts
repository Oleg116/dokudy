/** True when every word of the query occurs in the text; ignores case, accents and commas. */
export function matchesQuery(text: string, query: string): boolean {
  const haystack = normalize(text);
  return normalize(query)
    .split(/\s+/)
    .every((word) => haystack.includes(word));
}

/** Ignores case, accents, commas and the kind of apostrophe. */
export function normalize(text: string): string {
  return text
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[’`ʼ]/g, "'")
    .replace(/,/g, ' ')
    .trim();
}
