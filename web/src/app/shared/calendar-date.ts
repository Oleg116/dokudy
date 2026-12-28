/** Dates without a time, as the API uses them: yyyy-MM-dd. Such strings sort chronologically. */

const DAY_MS = 86_400_000;
const FRIDAY = 4;

// The Swedish locale formats dates as yyyy-MM-dd.
const kyivFormat = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Kyiv' });

/** Today in Kyiv, whatever the time zone of the browser. */
export function kyivToday(now = new Date()): string {
  return kyivFormat.format(now);
}

/** Friday of this week, or null once it has passed. Weeks start on Monday. */
export function thisWeekend(today: string): string | null {
  const friday = addDays(today, FRIDAY - daysSinceMonday(today));
  return friday >= today ? friday : null;
}

/** Friday of next week; the API uses the same date by default. */
export function nextWeekend(today: string): string {
  return addDays(today, 7 + FRIDAY - daysSinceMonday(today));
}

/** Midnight in the browser's time zone, which is what the Material calendar works with. */
export function toLocalDate(date: string): Date {
  const [year, month, day] = date.split('-').map(Number);
  return new Date(year, month - 1, day);
}

export function fromLocalDate(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function daysSinceMonday(date: string): number {
  return (new Date(date).getUTCDay() + 6) % 7;
}

function addDays(date: string, days: number): string {
  // Plain dates are parsed as UTC, where every day has 24 hours.
  return new Date(Date.parse(date) + days * DAY_MS).toISOString().slice(0, 10);
}
