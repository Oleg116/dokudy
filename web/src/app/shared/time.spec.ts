import { durationParts, wallClock } from './time';

describe('time', () => {
  it('keeps the local time of the stop', () => {
    expect(new Date(wallClock('2027-01-08T23:51:00+01:00')).toISOString()).toBe(
      '2027-01-08T23:51:00.000Z',
    );
  });

  it('keeps plain dates on the same day', () => {
    expect(new Date(wallClock('2027-01-08')).toISOString()).toBe('2027-01-08T00:00:00.000Z');
  });

  it('splits minutes into hours and minutes', () => {
    expect(durationParts(376)).toEqual({ hours: 6, minutes: 16 });
  });
});
