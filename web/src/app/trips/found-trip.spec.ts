import { Trip } from '../api/trip.models';
import { createTrip } from '../testing/trips';
import { arrivalNote, isOutdated, likelyArrival, sortTrips, toFoundTrip } from './found-trip';

const origin = { slug: 'lviv', name: 'Львів' };
const krakow = toFoundTrip(createTrip(), origin, 2);
const kyiv = toFoundTrip(createTrip({ citySlug: 'kyiv', total: 15720, nights: 5 }), origin, 2);

describe('sortTrips', () => {
  it('keeps the API order by default', () => {
    expect(sortTrips([krakow, kyiv], 'recommended')).toEqual([krakow, kyiv]);
  });

  it('sorts by total and by length', () => {
    expect(sortTrips([krakow, kyiv], 'low')).toEqual([kyiv, krakow]);
    expect(sortTrips([kyiv, krakow], 'high')).toEqual([krakow, kyiv]);
    expect(sortTrips([kyiv, krakow], 'short')).toEqual([krakow, kyiv]);
  });
});

describe('dates of a trip', () => {
  // Leaves on 8 January and checks in on 9 January.
  const overnight = createTrip({
    checkIn: '2027-01-09',
    nights: 2,
    outbound: { ...krakow.outbound, arrival: '2027-01-09T07:10:00+01:00' },
  });

  it('is outdated from the day after departure, not after check-in', () => {
    expect(isOutdated(overnight, '2027-01-08')).toBe(false);
    expect(isOutdated(overnight, '2027-01-09')).toBe(true);
  });

  it('tells apart trips that share a check-in but leave on different days', () => {
    const later = createTrip({
      ...overnight,
      outbound: { ...krakow.outbound, departure: '2027-01-09T00:35:00+02:00' },
    });
    expect(toFoundTrip(overnight, origin, 1).id).not.toBe(toFoundTrip(later, origin, 1).id);
  });
});

describe('arrivalNote', () => {
  /** Leaves on 8 January. */
  const arriving = (arrival: string, delayMinutes: number, overrides: Partial<Trip>) =>
    createTrip({
      outbound: {
        ...krakow.outbound,
        arrival,
        duration: { scheduledMinutes: 600, likelyMinutes: 600 + delayMinutes, worstMinutes: 1200 },
      },
      ...overrides,
    });

  it('says nothing about an arrival on the same day', () => {
    expect(arrivalNote(arriving('2027-01-08T20:00:00+01:00', 0, {}))).toBeNull();
  });

  it('never calls an arrival after midnight a night on the way', () => {
    const trip = arriving('2027-01-09T03:00:00+01:00', 0, { checkIn: '2027-01-08' });
    expect(arrivalNote(trip)).toBe('night');
  });

  it('counts the usual border delay', () => {
    const trip = arriving('2027-01-08T23:46:00+01:00', 180, { checkIn: '2027-01-08' });
    expect(arrivalNote(trip)).toBe('night');
    expect(likelyArrival(trip.outbound)).toContain('2027-01-09T02:46');
  });

  it('knows when there is no room for the night of the arrival', () => {
    const trip = arriving('2027-01-09T03:00:00+01:00', 0, {
      checkIn: '2027-01-09',
      arrivalNightUnavailable: true,
    });
    expect(arrivalNote(trip)).toBe('nightUnavailable');
  });

  it.each([
    ['by timetable', '2027-01-09T07:00:00+01:00', 0],
    ['because of the border', '2027-01-08T23:30:00+01:00', 360],
  ])('knows about a night on the way %s', (_, arrival, delay) => {
    expect(arrivalNote(arriving(arrival, delay, { checkIn: '2027-01-09' }))).toBe('overnight');
  });
});
