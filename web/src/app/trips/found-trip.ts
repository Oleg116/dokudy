import { Origin, Trip, TripRoute } from '../api/trip.models';
import { calendarDay, wallClock } from '../shared/time';

/** A trip together with the search inputs the API does not repeat in its response. */
export interface FoundTrip extends Trip {
  id: string;
  origin: Origin;
  people: number;
  /** True for a trip restored without its border delays; see saved-trips.storage.ts. */
  borderDelaysRemoved?: boolean;
}

export function toFoundTrip(trip: Trip, origin: Origin, people: number): FoundTrip {
  const departure = calendarDay(trip.outbound.departure);
  const id = [origin.slug, trip.citySlug, departure, trip.checkIn, trip.nights, people].join('|');
  return { ...trip, id, origin, people };
}

/** True when the day of departure has passed. */
export function isOutdated(trip: Trip, today: string): boolean {
  return calendarDay(trip.outbound.departure) < today;
}

/**
 * What to say about the arrival:
 * - night: after midnight, and the price includes a room for the rest of that night;
 * - nightUnavailable: after midnight, but there is no room until the next day;
 * - nightOverBudget: after midnight, but a room for that night does not fit the budget;
 * - overnight: the night is spent on the way.
 */
export type ArrivalNote = 'night' | 'nightUnavailable' | 'nightOverBudget' | 'overnight';

export function arrivalNote(trip: Trip): ArrivalNote | null {
  if (trip.arrivalNightUnavailable) return 'nightUnavailable';
  if (trip.arrivalNightOverBudget) return 'nightOverBudget';
  // Check-in on the day before the arrival means that the night of the arrival is paid for.
  if (trip.withoutArrivalNight || trip.checkIn < calendarDay(likelyArrival(trip.outbound))) {
    return 'night';
  }
  return trip.checkIn > calendarDay(trip.outbound.departure) ? 'overnight' : null;
}

/** Local time of the arrival with a usual border delay; the API plans the stay around it. */
export function likelyArrival({ arrival, duration }: TripRoute): string {
  const delay = duration.likelyMinutes - duration.scheduledMinutes;
  return new Date(Date.parse(wallClock(arrival)) + delay * 60_000).toISOString();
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
