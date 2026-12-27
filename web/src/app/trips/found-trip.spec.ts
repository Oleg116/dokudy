import { createTrip } from '../testing/trips';
import { matchesQuery, sortTrips, toFoundTrip } from './found-trip';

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

describe('matchesQuery', () => {
  it.each(['', 'краків', 'ПОЛЬЩА', 'Краків, Польща'])('matches "%s"', (query) => {
    expect(matchesQuery('Краків Польща', query)).toBe(true);
  });

  it('accepts any kind of apostrophe', () => {
    expect(matchesQuery("Кам'янець-Подільський Україна", 'кам’янець')).toBe(true);
  });

  it('rejects other cities', () => {
    expect(matchesQuery('Краків Польща', 'Прага')).toBe(false);
  });
});
