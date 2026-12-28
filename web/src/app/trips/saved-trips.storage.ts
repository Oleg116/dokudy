import { CostItem, LaterCheckIn, Trip, TripLeg, TripRoute } from '../api/trip.models';
import { FoundTrip } from './found-trip';

export const SAVED_TRIPS_KEY = 'dokudy.saved-trips';

/** Returns no trips when the storage is blocked, and skips damaged ones. */
export function readSavedTrips(): FoundTrip[] {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(SAVED_TRIPS_KEY) ?? '[]');
    return Array.isArray(value) ? value.filter(isFoundTrip) : [];
  } catch {
    return [];
  }
}

/** Returns false when the browser refuses to store the trips. */
export function writeSavedTrips(trips: readonly FoundTrip[]): boolean {
  try {
    localStorage.setItem(SAVED_TRIPS_KEY, JSON.stringify(trips.map(withoutNakordoniData)));
    return true;
  } catch {
    return false;
  }
}

/** Nakordoni data may not be kept longer than 24 hours, so it is never written to the storage. */
function withoutNakordoniData(trip: FoundTrip): FoundTrip {
  if (![trip.outbound, trip.inbound].some(usesNakordoni)) return trip;
  return {
    ...trip,
    outbound: withoutBorderDelays(trip.outbound),
    inbound: withoutBorderDelays(trip.inbound),
    borderDelaysRemoved: true,
  };
}

function usesNakordoni(route: TripRoute): boolean {
  return route.legs.some((leg) => leg.border?.source === 'nakordoni');
}

/** The totals and the risk flag are calculated from the delays, so they go too. */
function withoutBorderDelays(route: TripRoute): TripRoute {
  if (!usesNakordoni(route)) return route;
  const { scheduledMinutes } = route.duration;
  return {
    ...route,
    duration: { scheduledMinutes, likelyMinutes: scheduledMinutes, worstMinutes: scheduledMinutes },
    connectionAtRisk: false,
    legs: route.legs.map((leg) => ({ ...leg, border: null })),
  };
}

/** Checks everything the page relies on: one wrong field would break the whole list. */
function isFoundTrip(value: unknown): value is FoundTrip {
  if (!isObject<FoundTrip>(value)) return false;
  const { origin, breakdown } = value;
  return (
    [value.id, value.citySlug, value.city, value.country, value.bookingUrl].every(isString) &&
    [value.nights, value.people, value.total, value.left].every(isNumber) &&
    [value.checkIn, value.checkOut].every(isDate) &&
    (value.hotel === null || isString(value.hotel)) &&
    isObject<FoundTrip['origin']>(origin) &&
    isString(origin.name) &&
    isObject<Trip['breakdown']>(breakdown) &&
    [breakdown.transport, breakdown.stay, breakdown.daily].every(isCost) &&
    isRoute(value.outbound) &&
    isRoute(value.inbound) &&
    // Missing in trips saved before the API had it.
    (value.withoutArrivalNight == null || isLaterCheckIn(value.withoutArrivalNight))
  );
}

function isLaterCheckIn(value: unknown): boolean {
  return (
    isObject<LaterCheckIn>(value) &&
    isDate(value.checkIn) &&
    (value.hotel === null || isString(value.hotel)) &&
    isString(value.bookingUrl) &&
    [value.nights, value.total, value.left].every(isNumber) &&
    isCost(value.stay)
  );
}

function isCost(value: unknown): boolean {
  return isObject<CostItem>(value) && isNumber(value.amount) && isString(value.priceType);
}

function isRoute(value: unknown): boolean {
  if (!isObject<TripRoute>(value)) return false;
  const { duration, legs } = value;
  return (
    [value.departure, value.arrival].every(isDate) &&
    isNumber(value.transfers) &&
    isObject<TripRoute['duration']>(duration) &&
    [duration.scheduledMinutes, duration.likelyMinutes, duration.worstMinutes].every(isNumber) &&
    Array.isArray(legs) &&
    legs.every(isLeg)
  );
}

function isLeg(value: unknown): boolean {
  if (!isObject<TripLeg>(value)) return false;
  const { border } = value;
  return (
    [value.mode, value.from, value.to].every(isString) &&
    [value.departure, value.arrival].every(isDate) &&
    [value.durationMinutes, value.price].every(isNumber) &&
    (border === null ||
      (isObject<NonNullable<TripLeg['border']>>(border) &&
        [border.likelyDelayMinutes, border.worstDelayMinutes].every(isNumber)))
  );
}

function isObject<T>(value: unknown): value is { [K in keyof T]?: unknown } {
  return typeof value === 'object' && value !== null;
}

function isString(value: unknown): value is string {
  return typeof value === 'string';
}

function isNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value);
}

function isDate(value: unknown): boolean {
  return isString(value) && /^\d{4}-\d{2}-\d{2}/.test(value) && !Number.isNaN(Date.parse(value));
}
