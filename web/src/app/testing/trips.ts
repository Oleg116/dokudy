import { Trip, TripRoute } from '../api/trip.models';

const route: TripRoute = {
  departure: '2027-01-08T18:35:00+02:00',
  arrival: '2027-01-08T23:44:00+01:00',
  duration: { scheduledMinutes: 369, likelyMinutes: 429, worstMinutes: 549 },
  transfers: 0,
  connectionAtRisk: false,
  price: 2520,
  legs: [
    {
      mode: 'train',
      line: 'IC',
      operator: 'PKP Intercity',
      from: 'Львів-Головний',
      to: 'Kraków Główny',
      departure: '2027-01-08T18:35:00+02:00',
      arrival: '2027-01-08T23:44:00+01:00',
      durationMinutes: 369,
      price: 2520,
      priceType: 'estimate',
      border: {
        likelyDelayMinutes: 60,
        worstDelayMinutes: 180,
        source: 'nakordoni',
        crossing: 'Шегині',
        updatedAt: '2026-12-21T10:00:00+02:00',
        sourceUrl: 'https://nakordoni.eu/',
      },
    },
  ],
};

export function createTrip(overrides: Partial<Trip> = {}): Trip {
  const cost = { priceType: 'estimate', updatedAt: '2026-12-21' } as const;
  return {
    citySlug: 'krakow',
    city: 'Краків',
    country: 'PL',
    nights: 3,
    checkIn: '2027-01-08',
    checkOut: '2027-01-11',
    total: 22990,
    left: 2010,
    hotel: 'Hostel',
    breakdown: {
      transport: { amount: 5040, ...cost },
      stay: { amount: 4350, ...cost, priceType: 'sandbox' },
      daily: { amount: 13600, ...cost },
    },
    outbound: route,
    inbound: route,
    bookingUrl: 'https://www.booking.com/searchresults.uk.html',
    arrivalNightUnavailable: false,
    arrivalNightOverBudget: false,
    withoutArrivalNight: null,
    ...overrides,
  };
}
