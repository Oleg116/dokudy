import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideAppInitializer } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import uk from '../../public/i18n/uk.json';
import { App } from './app';
import { Trip, TripSearchResponse } from './api/trip.models';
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

  async function openPage({ destinationsFail = false } = {}) {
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
    const destinations = http.expectOne('/api/destinations');
    if (destinationsFail) destinations.flush(null, { status: 500, statusText: 'Server Error' });
    else {
      destinations.flush([
        { slug: 'krakow', name: 'Краків', country: 'PL' },
        { slug: 'lviv', name: 'Львів', country: 'UA' },
        { slug: 'kyiv', name: 'Київ', country: 'UA' },
      ]);
    }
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

  describe('destination', () => {
    async function suggest(text: string) {
      page.querySelector<HTMLElement>('#destination')!.dispatchEvent(new Event('focusin'));
      await type('#destination', text);
      return [...document.querySelectorAll<HTMLElement>('mat-option')];
    }

    it('suggests cities by country, without the city of departure', async () => {
      await openPage();
      const texts = (await suggest('україна')).map((option) => option.textContent!.trim());
      expect(texts).toEqual(['Львів, Україна']);
    });

    it('is sent when chosen and left out when cleared', async () => {
      await openPage();
      (await suggest('польща'))[0].click();
      await fixture.whenStable();
      expect(page.querySelector<HTMLInputElement>('#destination')!.value).toBe('Краків');
      expect(submit().request.body.destination).toBe('krakow');

      await type('#destination', '');
      expect(submit().request.body.destination).toBeUndefined();
    });

    it('accepts a typed name but no other text', async () => {
      await openPage();
      await type('#destination', ' краків ');
      expect(submit().request.body.destination).toBe('krakow');

      for (const text of ['Крак', 'Київ']) {
        await type('#destination', text);
        page.querySelector('form')!.dispatchEvent(new Event('submit'));
        await fixture.whenStable();
        http.expectNone('/api/trips/search');
        expect(page.querySelector('form')!.textContent).toContain('Оберіть місто зі списку');
      }
    });

    it('does not stop a search for anywhere when the list fails to load', async () => {
      await openPage({ destinationsFail: true });
      expect(page.querySelector('form')!.textContent).toContain('можна шукати будь-куди');
      expect(submit().request.body.destination).toBeUndefined();
    });
  });

  it('shows the departure day of the search, not the check-in of a trip', async () => {
    await openPage();
    const trip = createTrip({ checkIn: '2027-01-09' });
    trip.outbound = { ...trip.outbound, arrival: '2027-01-09T07:10:00+01:00' };
    submit().flush({
      ...emptyResponse,
      trips: [trip],
      unavailable: [{ citySlug: 'praha', city: 'Прага', reason: 'notEnoughTime' }],
    });
    await fixture.whenStable();
    expect(page.querySelector('[role=status]')!.textContent).toContain('виїзд 8 січня');
    expect(page.querySelector('.notes')!.textContent).toContain(
      'Дорога задовга для цих дат: Прага.',
    );
    const note = 'Ніч у дорозі, заселення 9 січня';
    expect(page.querySelector('app-trip-card')!.textContent).toContain(note);
    await click('app-trip-card .view');
    expect(document.querySelector('app-trip-details-dialog')!.textContent).toContain(note);
  });

  it('offers the minimum budget when nothing fits', async () => {
    await openPage();
    submit().flush({ ...emptyResponse, minimumBudget: 31000 });
    await fixture.whenStable();
    await click('.empty button');
    expect(http.expectOne('/api/trips/search').request.body.budget).toBe(31000);
    await fixture.whenStable();
    expect(page.querySelector<HTMLInputElement>('#budget')!.value).toBe('31000');
  });

  it('shows an error and retries', async () => {
    await openPage();
    submit().flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    expect(page.querySelector('.empty')!.textContent).toContain('Не вдалося отримати ціни');
    await click('.empty button');
    http.expectOne('/api/trips/search');
  });

  describe('arrival at night', () => {
    const later = {
      checkIn: '2027-01-09',
      nights: 2,
      hotel: 'Later Hostel',
      stay: { amount: 2400, priceType: 'sandbox', updatedAt: '2026-12-21' },
      total: 14490,
      left: 10510,
      bookingUrl: 'https://www.booking.com/later',
    } as const;
    const trip = createTrip({ total: 15690, left: 9310, withoutArrivalNight: later });
    trip.outbound = {
      ...trip.outbound,
      arrival: '2027-01-08T23:46:00+01:00',
      duration: { scheduledMinutes: 600, likelyMinutes: 780, worstMinutes: 1200 },
    };

    // Intl separates thousands with a non-breaking space.
    const text = (element: Element) => element.textContent!.replace(/\s+/g, ' ');

    async function find(found: Trip) {
      await openPage();
      submit().flush({ ...emptyResponse, trips: [found] });
      await fixture.whenStable();
      return page.querySelector('app-trip-card')!;
    }

    it('shows both prices on the card and in the details', async () => {
      const card = await find(trip);
      expect(text(card)).toContain('Приїзд уночі, близько 02:46. Ціна з житлом на цю ніч');
      expect(text(card)).toContain('15 690');
      expect(text(card)).toContain('Без ночі приїзду: 14 490');

      await click('app-trip-card .view');
      const section = document.querySelector('app-trip-details-dialog .later')!;
      expect(text(section)).toContain('Заселення 9 січня, 2 ночі');
      expect(text(section)).toContain('Later Hostel');
      expect(text(section)).toContain('14 490');
      expect(section.querySelector('a')!.getAttribute('href')).toBe(later.bookingUrl);
    });

    it('warns when a room for that night does not fit the budget', async () => {
      const card = await find({
        ...trip,
        checkIn: '2027-01-09',
        nights: 2,
        arrivalNightOverBudget: true,
        withoutArrivalNight: null,
      });
      const warning =
        'Приїзд уночі, близько 02:46. Житло на цю ніч не вміщується в бюджет, заселення 9 січня';
      expect(text(card.querySelector('.warning')!)).toContain(warning);
      expect(text(card)).not.toContain('Ніч у дорозі');

      await click('app-trip-card .view');
      expect(text(document.querySelector('app-trip-details-dialog')!)).toContain(warning);
    });

    it('says when there is no room for that night', async () => {
      const card = await find({
        ...trip,
        checkIn: '2027-01-09',
        arrivalNightUnavailable: true,
        withoutArrivalNight: null,
      });
      expect(text(card)).toContain('Житла на цю ніч немає, заселення 9 січня');
    });

    it('does not name the time in a saved trip without its border delays', async () => {
      await find(trip);
      await click('app-trip-card .save');
      TestBed.resetTestingModule();
      await openPage();
      await openSaved();
      const card = page.querySelector('app-trip-card')!;
      expect(text(card)).toContain('Приїзд уночі. Ціна з житлом на цю ніч');
    });
  });

  it('explains prominently why nothing was found and suggests another date', async () => {
    await openPage();
    submit().flush({
      ...emptyResponse,
      unavailable: [{ citySlug: 'berlin', city: 'Берлін', reason: 'notEnoughTime' }],
    });
    await fixture.whenStable();
    const box = page.querySelector('.empty')!.textContent;
    expect(box).toContain('Дорога задовга для цих дат: Берлін.');
    expect(box).toContain('Спробуйте іншу дату');
    expect(page.querySelector('.notes')!.textContent).not.toContain('Берлін');
  });

  it('shows what the API says about the dates until another date is chosen', async () => {
    await openPage();
    const text = 'На ці дати ще немає розкладу. Оберіть ближчу дату.';
    submit().flush({ errors: { checkIn: [text] } }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();
    expect(page.querySelector('#when-error')!.textContent).toBe(text);
    expect(document.activeElement!.getAttribute('aria-labelledby')).toContain('when-label');
    expect(page.querySelector('.empty')!.textContent).toContain('Оберіть іншу дату');
    expect(page.querySelector('.empty button')).toBeNull();

    await choose('when-label', 'Ці вихідні');
    expect(page.querySelector('#when-error')).toBeNull();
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
