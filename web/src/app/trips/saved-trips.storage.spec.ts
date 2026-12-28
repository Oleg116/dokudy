import { createTrip } from '../testing/trips';
import { toFoundTrip } from './found-trip';
import { readSavedTrips, SAVED_TRIPS_KEY, writeSavedTrips } from './saved-trips.storage';

const origin = { slug: 'lviv', name: 'Львів' };
const trip = toFoundTrip(createTrip(), origin, 2);

describe('saved trips storage', () => {
  beforeEach(() => localStorage.clear());

  it('never writes Nakordoni data, nor the totals based on it', () => {
    expect(writeSavedTrips([trip])).toBe(true);
    expect(localStorage.getItem(SAVED_TRIPS_KEY)).not.toContain('nakordoni');

    const [saved] = readSavedTrips();
    expect(saved.borderDelaysRemoved).toBe(true);
    expect(saved.outbound.legs[0].border).toBeNull();
    expect(saved.outbound.duration).toEqual({
      scheduledMinutes: 369,
      likelyMinutes: 369,
      worstMinutes: 369,
    });
  });

  it('reads trips saved before there was a second price', () => {
    const { withoutArrivalNight, arrivalNightUnavailable, arrivalNightOverBudget, ...old } = trip;
    localStorage.setItem(SAVED_TRIPS_KEY, JSON.stringify([old]));
    expect(readSavedTrips()).toHaveLength(1);
  });

  it('keeps our own border estimates', () => {
    const route = structuredClone(trip.outbound);
    route.legs[0].border!.source = 'estimate';
    const estimated = { ...trip, outbound: route, inbound: route };
    writeSavedTrips([estimated]);
    expect(readSavedTrips()).toEqual([estimated]);
  });

  it.each(['', 'null', '{}', '"text"', '[null, 1, {}]', '[{'])(
    'reads "%s" as no trips',
    (value) => {
      localStorage.setItem(SAVED_TRIPS_KEY, value);
      expect(readSavedTrips()).toEqual([]);
    },
  );

  it.each([
    ['date', { checkIn: '2027-99-99' }],
    ['route', { outbound: { ...trip.outbound, legs: null } }],
    ['second price', { withoutArrivalNight: { total: 1 } }],
    ['price', { breakdown: { ...trip.breakdown, stay: null } }],
  ])('skips only the trip with a damaged %s', (_, damage) => {
    const damaged = { ...trip, id: 'damaged', ...damage };
    localStorage.setItem(SAVED_TRIPS_KEY, JSON.stringify([damaged, trip]));
    expect(readSavedTrips().map((saved) => saved.id)).toEqual([trip.id]);
  });
});
