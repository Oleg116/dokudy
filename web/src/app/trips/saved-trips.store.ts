import { computed, Injectable, signal } from '@angular/core';
import { FoundTrip } from './found-trip';

/** Kept in memory only: prices go stale, and Nakordoni data may not be stored longer than 24 hours. */
@Injectable({ providedIn: 'root' })
export class SavedTripsStore {
  private readonly saved = signal<readonly FoundTrip[]>([]);
  private readonly ids = computed(() => new Set(this.saved().map((trip) => trip.id)));

  readonly trips = this.saved.asReadonly();
  readonly count = computed(() => this.saved().length);

  has(trip: FoundTrip): boolean {
    return this.ids().has(trip.id);
  }

  toggle(trip: FoundTrip): void {
    this.saved.update((trips) =>
      trips.some((t) => t.id === trip.id)
        ? trips.filter((t) => t.id !== trip.id)
        : [...trips, trip],
    );
  }
}
