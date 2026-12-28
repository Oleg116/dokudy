import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideAppInitializer } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import uk from '../../public/i18n/uk.json';
import { App } from './app';
import { TripSearchResponse } from './api/trip.models';
import { provideI18n } from './i18n/provide-i18n';
import { registerIcons } from './shared/icons';
import { createTrip } from './testing/trips';
import { SAVED_TRIPS_KEY } from './trips/saved-trips.storage';

const emptyResponse: TripSearchResponse = {
  trips: [],
  minimumBudget: null,
  unavailable: [],
  datesAssumed: true,
};

describe('App', () => {
  let fixture: ComponentFixture<App>;
  let http: HttpTestingController;
  let page: HTMLElement;

  beforeEach(() => {
    localStorage.clear();
    // Monday
    vi.useFakeTimers({ toFake: ['Date'], now: new Date('2026-12-28T10:00:00Z') });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  async function openPage() {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideI18n(),
        provideAppInitializer(registerIcons),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(App);
    page = fixture.nativeElement;
    fixture.detectChanges();
    http.expectOne('/i18n/uk.json').flush(uk);
    // Not whenStable(): the origins request is still pending.
    fixture.detectChanges();
    TestBed.tick();
    http.expectOne('/api/origins').flush([
      { slug: 'kyiv', name: 'Київ' },
      { slug: 'lviv', name: 'Львів' },
    ]);
    http.match('/api/events').forEach((request) => request.flush(null));
    await fixture.whenStable();
  }

  function submit() {
    page.querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    return http.expectOne('/api/trips/search');
  }

  async function click(selector: string) {
    page.querySelector<HTMLElement>(selector)!.click();
    await fixture.whenStable();
  }

  async function type(selector: string, value: string) {
    const input = page.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  async function options(labelId: string) {
    page.querySelector<HTMLElement>(`[aria-labelledby~="${labelId}"]`)!.click();
    await fixture.whenStable();
    return [...document.querySelectorAll<HTMLElement>('mat-option')];
  }

  async function choose(labelId: string, text: string) {
    (await options(labelId)).find((option) => option.textContent!.includes(text))!.click();
    await fixture.whenStable();
  }

  async function openSaved() {
    HTMLElement.prototype.scrollIntoView ??= () => undefined;
    await click('nav button:last-child');
  }

  it('searches with the form values and shows the trips', async () => {
    await openPage();
    const request = submit();
    expect(request.request.body).toEqual({
      budget: 25000,
      origin: 'kyiv',
      people: 1,
      nights: 2,
      checkIn: '2027-01-08',
    });
    expect(page.querySelector('[role=status]')!.textContent).toContain('куди можна доїхати');
    expect(page.querySelector('.progress')!.textContent).not.toContain('%');

    request.flush({ ...emptyResponse, trips: [createTrip()] });
    await fixture.whenStable();

    expect(page.querySelector('app-trip-card')!.textContent).toContain('Краків');
    expect(page.querySelector('app-trip-card')!.textContent).toContain('3 ночі');
    expect(page.querySelector('[role=status]')!.textContent).toContain('Знайдено 1 поїздку');
    expect(page.querySelector('[role=status]')!.textContent).toContain('виїзд 8 січня');
    expect(page.querySelector('.notes')!.textContent).toContain('Ми не бачимо, чи є вільні місця');
  });

  it('does not search with an invalid budget', async () => {
    await openPage();
    await type('#budget', '0');
    page.querySelector('form')!.dispatchEvent(new Event('submit'));
    http.expectNone('/api/trips/search');
  });

  it('filters found trips by country without a new search', async () => {
    await openPage();
    const trips = [createTrip(), createTrip({ citySlug: 'kyiv', city: 'Київ', country: 'UA' })];
    submit().flush({ ...emptyResponse, trips });
    await type('#destination', 'польща');
    expect(page.querySelectorAll('app-trip-card').length).toBe(1);

    await type('#destination', 'Лісабон');
    expect(page.querySelector('.empty')!.textContent).toContain('Такого напрямку');
    http.expectNone('/api/trips/search');
  });

  it('offers the minimum budget when nothing fits', async () => {
    await openPage();
    submit().flush({ ...emptyResponse, minimumBudget: 31000 });
    await fixture.whenStable();
    await click('.empty button');
    expect(http.expectOne('/api/trips/search').request.body.budget).toBe(31000);
  });

  it('shows an error and retries', async () => {
    await openPage();
    submit().flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    expect(page.querySelector('.empty')!.textContent).toContain('Не вдалося отримати ціни');
    await click('.empty button');
    http.expectOne('/api/trips/search');
  });

  it('keeps saved trips after a new search', async () => {
    await openPage();
    submit().flush({ ...emptyResponse, trips: [createTrip()] });
    await fixture.whenStable();
    await click('app-trip-card .save');
    expect(page.querySelector('.count')!.textContent).toBe('1');

    submit().flush(emptyResponse);
    await openSaved();
    expect(page.querySelectorAll('app-trip-card').length).toBe(1);
  });

  it('shows the route and the Nakordoni attribution in the details', async () => {
    await openPage();
    submit().flush({ ...emptyResponse, trips: [createTrip()] });
    await fixture.whenStable();
    await click('app-trip-card .view');

    const dialog = document.querySelector('app-trip-details-dialog')!;
    expect(dialog.textContent).toContain('18:35');
    expect(dialog.textContent).toContain('23:44');
    expect(dialog.textContent).toContain('6 год 9 хв за розкладом');
    expect(dialog.textContent).toContain('зазвичай +1 год, щонайбільше +3 год.');
    expect(dialog.querySelector('a[href="https://nakordoni.eu/"]')!.textContent).toBe(
      'Data by nakordoni.eu',
    );
  });

  it('shows a trip to an unknown country', async () => {
    await openPage();
    submit().flush({ ...emptyResponse, trips: [createTrip({ country: '?' })] });
    await fixture.whenStable();
    expect(page.querySelector('app-trip-card .country')!.textContent).toContain('?');
  });

  describe('dates', () => {
    it('offers this weekend and lets the user change the length', async () => {
      await openPage();
      await choose('nights-label', '5 ночей');
      await choose('when-label', 'Ці вихідні');
      expect(submit().request.body).toMatchObject({ checkIn: '2027-01-01', nights: 2 });

      await choose('nights-label', '3 ночі');
      expect(submit().request.body).toMatchObject({ checkIn: '2027-01-01', nights: 3 });
    });

    it.each([
      ['Friday', '2027-01-01T10:00:00Z', true],
      // Still Friday in UTC.
      ['Saturday in Kyiv', '2027-01-01T22:30:00Z', false],
      ['Sunday', '2027-01-03T10:00:00Z', false],
    ])('on %s', async (_, now, offered) => {
      vi.setSystemTime(new Date(now));
      await openPage();
      const texts = (await options('when-label')).map((option) => option.textContent);
      expect(texts.some((text) => text!.includes('Ці вихідні'))).toBe(offered);
      expect(texts.some((text) => text!.includes('Наступні вихідні'))).toBe(true);
    });

    it('moves to next weekend when the page stayed open until Saturday', async () => {
      await openPage();
      await choose('when-label', 'Ці вихідні');
      await choose('nights-label', '3 ночі');
      vi.setSystemTime(new Date('2027-01-02T10:00:00Z'));
      expect(submit().request.body).toMatchObject({ checkIn: '2027-01-08', nights: 3 });
    });

    it('requires a custom date from today on and keeps the length', async () => {
      await openPage();
      await choose('nights-label', '5 ночей');
      await choose('when-label', 'Своя дата');
      await vi.waitFor(() => expect(page.querySelector('#date')).not.toBeNull());

      page.querySelector('form')!.dispatchEvent(new Event('submit'));
      http.expectNone('/api/trips/search');

      await click('#date');
      const day = (number: string) =>
        [...document.querySelectorAll<HTMLButtonElement>('.mat-calendar-body-cell')].find(
          (cell) => cell.textContent!.trim() === number,
        )!;
      expect(day('27').getAttribute('aria-disabled')).toBe('true');
      expect(day('28').querySelector('.mat-calendar-body-today')).not.toBeNull();
      day('30').click();
      await fixture.whenStable();
      expect(submit().request.body).toMatchObject({ checkIn: '2026-12-30', nights: 5 });

      vi.setSystemTime(new Date('2026-12-31T10:00:00Z'));
      page.querySelector('form')!.dispatchEvent(new Event('submit'));
      await fixture.whenStable();
      http.expectNone('/api/trips/search');
    });
  });

  describe('saved trips', () => {
    async function saveTrip() {
      submit().flush({ ...emptyResponse, trips: [createTrip()] });
      await fixture.whenStable();
      await click('app-trip-card .save');
    }

    async function reopenPage() {
      TestBed.resetTestingModule();
      await openPage();
      await openSaved();
    }

    it('are restored on the next visit and marked once their date has passed', async () => {
      await openPage();
      await saveTrip();

      vi.setSystemTime(new Date('2027-01-08T10:00:00Z'));
      await reopenPage();
      expect(page.querySelector('app-trip-card')!.textContent).toContain('Залишиться');
      expect(page.querySelector('[role=status]')!.textContent).toContain('в цьому браузері');

      vi.setSystemTime(new Date('2027-01-09T10:00:00Z'));
      await reopenPage();
      expect(page.querySelector('app-trip-card')!.textContent).toContain('Неактуальна');
      await click('app-trip-card .view');
      const dialog = document.querySelector('app-trip-details-dialog')!;
      expect(dialog.textContent).toContain('Дата виїзду вже минула');
      expect(dialog.textContent).toContain('Черги на кордоні у збережених');
      expect(dialog.querySelector('a[href*="booking.com"]')).toBeNull();
    });

    it('do not break the page when they are damaged', async () => {
      localStorage.setItem(SAVED_TRIPS_KEY, '{"oops');
      await openPage();
      await openSaved();
      expect(page.querySelector('.empty')!.textContent).toContain('Поки що нічого не збережено');
    });

    it('say so when the browser does not store them', async () => {
      const blocked = () => {
        throw new DOMException('Blocked', 'SecurityError');
      };
      vi.spyOn(Storage.prototype, 'getItem').mockImplementation(blocked);
      vi.spyOn(Storage.prototype, 'setItem').mockImplementation(blocked);
      await openPage();
      await saveTrip();
      await openSaved();
      expect(page.querySelectorAll('app-trip-card').length).toBe(1);
      expect(page.querySelector('[role=status]')!.textContent).toContain('Список зникне');
    });
  });
});
