import { matchesQuery } from './text-match';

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
