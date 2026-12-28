import { fromLocalDate, kyivToday, nextWeekend, thisWeekend, toLocalDate } from './calendar-date';

describe('kyivToday', () => {
  it.each([
    ['winter, before midnight', '2026-12-31T21:59:59Z', '2026-12-31'],
    ['winter, after midnight', '2026-12-31T22:00:00Z', '2027-01-01'],
    ['summer, before midnight', '2027-07-01T20:59:59Z', '2027-07-01'],
    ['summer, after midnight', '2027-07-01T21:00:00Z', '2027-07-02'],
  ])('uses the Kyiv date: %s', (_, now, expected) => {
    expect(kyivToday(new Date(now))).toBe(expected);
  });
});

describe('weekends', () => {
  it.each([
    ['Monday', '2026-12-28', '2027-01-01', '2027-01-08'],
    ['Thursday', '2026-12-31', '2027-01-01', '2027-01-08'],
    ['Friday', '2027-01-01', '2027-01-01', '2027-01-08'],
    ['Saturday', '2027-01-02', null, '2027-01-08'],
    ['Sunday', '2027-01-03', null, '2027-01-08'],
    ['the next Monday', '2027-01-04', '2027-01-08', '2027-01-15'],
    ['Friday before the clocks change', '2027-03-26', '2027-03-26', '2027-04-02'],
  ])('on %s', (_, today, current, next) => {
    expect(thisWeekend(today)).toBe(current);
    expect(nextWeekend(today)).toBe(next);
  });
});

describe('local dates', () => {
  it('keep the same day in both directions', () => {
    expect(toLocalDate('2027-01-08').getDate()).toBe(8);
    expect(fromLocalDate(toLocalDate('2027-01-08'))).toBe('2027-01-08');
  });
});
