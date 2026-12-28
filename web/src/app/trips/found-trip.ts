import { Origin, Trip } from '../api/trip.models';

/** A trip together with the search inputs the API does not repeat in its response. */
export interface FoundTrip extends Trip {
  id: string;
  origin: Origin;
  people: number;
  /** True for a trip restored without its border delays; see saved-trips.storage.ts. */
  borderDelaysRemoved?: boolean;
}

export function toFoundTrip(trip: Trip, origin: Origin, people: number): FoundTrip {
  const id = [origin.slug, trip.citySlug, trip.checkIn, trip.nights, people].join('|');
  return { ...trip, id, origin, people };
}

/** True when the day of departure has passed. */
export function isOutdated(trip: Trip, today: string): boolean {
  return trip.checkIn < today;
}

export type TripSort = 'recommended' | 'low' | 'high' | 'short';

/** Returns a new array; "recommended" keeps the order the API chose. */
export function sortTrips(trips: readonly FoundTrip[], sort: TripSort): FoundTrip[] {
  switch (sort) {
    case 'low':
      return [...trips].sort((a, b) => a.total - b.total);
    case 'high':
      return [...trips].sort((a, b) => b.total - a.total);
    case 'short':
      return [...trips].sort((a, b) => a.nights - b.nights);
    default:
      return [...trips];
  }
}

/** True when every word of the query occurs in the text; ignores case, accents and commas. */
export function matchesQuery(text: string, query: string): boolean {
  const haystack = normalize(text);
  return normalize(query)
    .split(/\s+/)
    .every((word) => haystack.includes(word));
}

function normalize(text: string): string {
  return text
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[’`ʼ]/g, "'")
    .replace(/,/g, ' ')
    .trim();
}
