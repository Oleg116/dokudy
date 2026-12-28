import { computed, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter, fromEvent } from 'rxjs';
import { FoundTrip } from './found-trip';
import { readSavedTrips, SAVED_TRIPS_KEY, writeSavedTrips } from './saved-trips.storage';

@Injectable({ providedIn: 'root' })
export class SavedTripsStore {
  private readonly saved = signal<readonly FoundTrip[]>(readSavedTrips());
  private readonly ids = computed(() => new Set(this.saved().map((trip) => trip.id)));
  private readonly stored = signal(true);

  readonly trips = this.saved.asReadonly();
  readonly count = computed(() => this.saved().length);
  /** False when the browser refused to store the list, so it lives only as long as the page. */
  readonly persistent = this.stored.asReadonly();

  constructor() {
    // Another tab changed the list; without this, the next change here would undo it.
    fromEvent<StorageEvent>(window, 'storage')
      .pipe(
        // The key is null when the whole storage was cleared.
        filter((event) => event.key === SAVED_TRIPS_KEY || event.key === null),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.saved.set(readSavedTrips()));
  }

  has(trip: FoundTrip): boolean {
    return this.ids().has(trip.id);
  }

  toggle(trip: FoundTrip): void {
    this.saved.update((trips) =>
      trips.some((t) => t.id === trip.id)
        ? trips.filter((t) => t.id !== trip.id)
        : [...trips, trip],
    );
    this.stored.set(writeSavedTrips(this.saved()));
  }
}
