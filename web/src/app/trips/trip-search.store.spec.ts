import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TripSearchParams, TripSearchStore } from './trip-search.store';

const params: TripSearchParams = {
  budget: 25000,
  origin: { slug: 'kyiv', name: 'Київ' },
  destination: null,
  people: 1,
  nights: 2,
  checkIn: '2027-01-08',
};
const response = { trips: [], minimumBudget: null, unavailable: [], datesAssumed: false };

describe('TripSearchStore stages', () => {
  let store: TripSearchStore;
  let http: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    store = TestBed.inject(TripSearchStore);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => vi.useRealTimers());

  it('change with time and stay at the last one', () => {
    store.search(params);
    expect(store.stage()).toBe('cities');
    vi.advanceTimersByTime(6_000);
    expect(store.stage()).toBe('routes');
    vi.advanceTimersByTime(19_000);
    expect(store.stage()).toBe('stays');
    vi.advanceTimersByTime(600_000);
    expect(store.stage()).toBe('stays');
  });

  it('start again with a new search', () => {
    store.search(params);
    vi.advanceTimersByTime(5_000);
    store.search(params);
    vi.advanceTimersByTime(5_000);
    expect(store.stage()).toBe('cities');
  });

  it('never replace the result', () => {
    store.search(params);
    http.expectOne('/api/trips/search').flush(response);
    vi.advanceTimersByTime(60_000);
    expect(store.status()).toBe('success');
  });

  it('never replace an error', () => {
    store.search(params);
    http
      .expectOne('/api/trips/search')
      .flush(null, { status: 503, statusText: 'Service Unavailable' });
    vi.advanceTimersByTime(60_000);
    expect(store.status()).toBe('error');
  });
});
