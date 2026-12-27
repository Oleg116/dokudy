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

  beforeEach(async () => {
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
  });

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

  it('searches with the form values and shows the trips', async () => {
    const request = submit();
    expect(request.request.body).toEqual({
      budget: 25000,
      origin: 'kyiv',
      people: 1,
      nights: null,
    });
    expect(page.querySelectorAll('.skeleton').length).toBe(6);

    request.flush({ ...emptyResponse, trips: [createTrip()] });
    await fixture.whenStable();

    expect(page.querySelector('app-trip-card')!.textContent).toContain('Краків');
    expect(page.querySelector('app-trip-card')!.textContent).toContain('3 ночі');
    expect(page.querySelector('[role=status]')!.textContent).toContain('Знайдено 1 поїздку');
    expect(page.querySelector('[role=status]')!.textContent).toContain('виїзд 8 січня');
  });

  it('does not search with an invalid budget', async () => {
    await type('#budget', '0');
    page.querySelector('form')!.dispatchEvent(new Event('submit'));
    http.expectNone('/api/trips/search');
  });

  it('filters found trips by country without a new search', async () => {
    const trips = [createTrip(), createTrip({ citySlug: 'kyiv', city: 'Київ', country: 'UA' })];
    submit().flush({ ...emptyResponse, trips });
    await type('#destination', 'польща');
    expect(page.querySelectorAll('app-trip-card').length).toBe(1);

    await type('#destination', 'Лісабон');
    expect(page.querySelector('.empty')!.textContent).toContain('Такого напрямку');
    http.expectNone('/api/trips/search');
  });

  it('offers the minimum budget when nothing fits', async () => {
    submit().flush({ ...emptyResponse, minimumBudget: 31000 });
    await fixture.whenStable();
    await click('.empty button');
    expect(http.expectOne('/api/trips/search').request.body.budget).toBe(31000);
  });

  it('shows an error and retries', async () => {
    submit().flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    expect(page.querySelector('.empty')!.textContent).toContain('Не вдалося отримати ціни');
    await click('.empty button');
    http.expectOne('/api/trips/search');
  });

  it('keeps saved trips after a new search', async () => {
    submit().flush({ ...emptyResponse, trips: [createTrip()] });
    await fixture.whenStable();
    await click('app-trip-card .save');
    expect(page.querySelector('.count')!.textContent).toBe('1');

    submit().flush(emptyResponse);
    HTMLElement.prototype.scrollIntoView ??= () => undefined;
    await click('nav button:last-child');
    expect(page.querySelectorAll('app-trip-card').length).toBe(1);
  });

  it('shows the route and the Nakordoni attribution in the details', async () => {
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
});
