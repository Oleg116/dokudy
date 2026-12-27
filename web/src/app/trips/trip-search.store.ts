import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { TripApi } from '../api/trip-api';
import { Origin, TripSearchResponse } from '../api/trip.models';
import { toFoundTrip } from './found-trip';

export interface TripSearchParams {
  budget: number;
  origin: Origin;
  people: number;
  nights: number | null;
}

export type SearchErrorKey = 'generic' | 'invalid' | 'tooMany' | 'unavailable';

type SearchState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'success'; response: TripSearchResponse }
  | { status: 'error'; error: SearchErrorKey };

@Injectable({ providedIn: 'root' })
export class TripSearchStore {
  private readonly api = inject(TripApi);
  private readonly state = signal<SearchState>({ status: 'idle' });
  private request?: Subscription;

  /** Parameters of the latest search, not of the form. */
  readonly params = signal<TripSearchParams | null>(null);
  /** Filters trips already found; the API has no destination parameter. */
  readonly destination = signal('');

  readonly status = computed(() => this.state().status);
  readonly error = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state.error : null;
  });
  readonly response = computed(() => {
    const state = this.state();
    return state.status === 'success' ? state.response : null;
  });
  readonly trips = computed(() => {
    const params = this.params();
    const response = this.response();
    if (!params || !response) return [];
    return response.trips.map((trip) => toFoundTrip(trip, params.origin, params.people));
  });

  search(params: TripSearchParams): void {
    // A new search replaces the one still running.
    this.request?.unsubscribe();
    this.params.set(params);
    this.state.set({ status: 'loading' });
    this.request = this.api.searchTrips({ ...params, origin: params.origin.slug }).subscribe({
      next: (response) => this.state.set({ status: 'success', response }),
      error: (error: HttpErrorResponse) =>
        this.state.set({ status: 'error', error: toErrorKey(error.status) }),
    });
  }

  retry(): void {
    const params = this.params();
    if (params) this.search(params);
  }
}

function toErrorKey(status: number): SearchErrorKey {
  switch (status) {
    case 400:
      return 'invalid';
    case 429:
      return 'tooMany';
    case 503:
      return 'unavailable';
    default:
      return 'generic';
  }
}
