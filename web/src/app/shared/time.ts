/**
 * The API returns local time at each stop with its UTC offset. Travellers need that local time,
 * not their browser's, so the offset is dropped and the value is formatted as UTC.
 * Plain dates (yyyy-MM-dd) need this too: translocoDate reads them as midnight in the browser's zone.
 */
export function wallClock(value: string): string {
  return value.includes('T') ? `${value.slice(0, 19)}Z` : `${value}T00:00:00Z`;
}

/** The local day of an API time, as yyyy-MM-dd. */
export function calendarDay(value: string): string {
  return value.slice(0, 10);
}

/** Parameters for the "units.duration" translation. */
export function durationParts(totalMinutes: number): { hours: number; minutes: number } {
  return { hours: Math.floor(totalMinutes / 60), minutes: totalMinutes % 60 };
}
