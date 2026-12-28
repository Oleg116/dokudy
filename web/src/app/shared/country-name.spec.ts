import { countryName } from './country-name';

describe('countryName', () => {
  it('names the country in the given language', () => {
    expect(countryName('DE', 'uk')).toBe('Німеччина');
    expect(countryName('DE', 'en')).toBe('Germany');
  });

  it.each(['XX', 'nonsense', ''])('returns the unknown code "%s" as it is', (code) => {
    expect(countryName(code, 'uk')).toBe(code);
  });
});
