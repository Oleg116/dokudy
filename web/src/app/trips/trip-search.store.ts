import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { finalize, map, merge, Subscription, timer } from 'rxjs';
import { TripApi } from '../api/trip-api';
import { Destination, Origin, TripSearchResponse } from '../api/trip.models';
import { toFoundTrip } from './found-trip';

export interface TripSearchParams {
  budget: number;
  origin: Origin;
  /** Null means anywhere. */
  destination: Destination | null;
  people: number;
  nights: number | null;
  /** The day of departure, yyyy-MM-dd. */
  checkIn: string;
}

/**
 * What the page says while the user waits. The API does not report its progress,
 * so the stages follow the usual pace of a first search, and the last one stays until the end.
 */
export type SearchStage = 'cities' | 'routes' | 'stays';

const LATER_STAGES: readonly { stage: SearchStage; afterMs: number }[] = [
  { stage: 'routes', afterMs: 6_000 },
  { stage: 'stays', afterMs: 25_000 },
];

export type SearchErrorKey = 'dates' | 'generic' | 'invalid' | 'tooMany' | 'unavailable';

type SearchState =
  | { status: 'idle' }
  | { status: 'loading'; stage: SearchStage }
  | { status: 'success'; response: TripSearchResponse }
  | { status: 'error'; error: SearchErrorKey; checkInError: string | null };

@Injectable({ providedIn: 'root' })
export class TripSearchStore {
  private readonly api = inject(TripApi);
  private readonly state = signal<SearchState>({ status: 'idle' });
  private request?: Subscription;

  /** Parameters of the latest search, not of the form. */
  readonly params = signal<TripSearchParams | null>(null);

  readonly status = computed(() => this.state().status);
  readonly error = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state.error : null;
  });
  /** The API's own explanation of what is wrong with the dates. */
  readonly checkInError = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state.checkInError : null;
  });
  readonly stage = computed(() => {
    const state = this.state();
    return state.status === 'loading' ? state.stage : null;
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
    this.state.set({ status: 'loading', stage: 'cities' });

    const stages = merge(
      ...LATER_STAGES.map(({ stage, afterMs }) => timer(afterMs).pipe(map(() => stage))),
    ).subscribe((stage) => this.state.set({ status: 'loading', stage }));

    this.request = this.api
      .searchTrips({
        ...params,
        origin: params.origin.slug,
        destination: params.destination?.slug,
      })
      // Also runs when a new search replaces this one.
      .pipe(finalize(() => stages.unsubscribe()))
      .subscribe({
        next: (response) => this.state.set({ status: 'success', response }),
        error: (error: HttpErrorResponse) => {
          const checkInError = getCheckInError(error);
          this.state.set({
            status: 'error',
            error: checkInError ? 'dates' : toErrorKey(error.status),
            checkInError,
          });
        },
      });
  }

  retry(): void {
    const params = this.params();
    if (params) this.search(params);
  }
}

/** Reads errors.checkIn of a validation problem (RFC 9457). */
function getCheckInError({ status, error }: HttpErrorResponse): string | null {
  const text: unknown = status === 400 ? error?.errors?.checkIn?.[0] : null;
  return typeof text === 'string' ? text : null;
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
