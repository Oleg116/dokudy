import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormField, MatPrefix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatOption, MatSelect } from '@angular/material/select';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { TranslocoCurrencyPipe, TranslocoDatePipe } from '@jsverse/transloco-locale';
import { UnavailableReason } from '../api/trip.models';
import { countryName } from '../shared/country-name';
import { IconName } from '../shared/icons';
import { wallClock } from '../shared/time';
import { FoundTrip, matchesQuery, sortTrips, TripSort } from './found-trip';
import { SavedTripsStore } from './saved-trips.store';
import { TripCard } from './trip-card';
import { TripDetailsDialog } from './trip-details-dialog';
import { SearchStage, TripSearchStore } from './trip-search.store';

export type View = 'explore' | 'saved';

type EmptyState = 'idle' | 'saved' | 'budget' | 'nothing' | 'destination';

const STAGE_ICONS: Record<SearchStage, IconName> = {
  cities: 'compass',
  routes: 'train',
  stays: 'wallet',
};

const REASONS: UnavailableReason[] = ['noAccommodation', 'noRoute', 'sourceFailed'];

@Component({
  selector: 'app-trip-results',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButton,
    MatFormField,
    MatIcon,
    MatOption,
    MatPrefix,
    MatSelect,
    TranslocoCurrencyPipe,
    TranslocoDatePipe,
    TranslocoDirective,
    TripCard,
  ],
  templateUrl: './trip-results.html',
  styleUrl: './trip-results.scss',
})
export class TripResults {
  private readonly dialog = inject(MatDialog);
  private readonly transloco = inject(TranslocoService);
  protected readonly search = inject(TripSearchStore);
  protected readonly savedTrips = inject(SavedTripsStore);

  readonly view = input.required<View>();
  readonly explore = output<void>();

  protected readonly stageIcons = STAGE_ICONS;
  protected readonly wallClock = wallClock;
  protected readonly sort = signal<TripSort>('recommended');
  protected readonly sortOptions: TripSort[] = ['recommended', 'low', 'high', 'short'];
  protected readonly skeletons = Array.from({ length: 3 }, (_, i) => i);

  /** What the page shows; saved trips do not depend on the state of the search. */
  protected readonly status = computed(() =>
    this.view() === 'saved' ? 'success' : this.search.status(),
  );

  protected readonly trips = computed(() => {
    if (this.view() === 'saved') return sortTrips(this.savedTrips.trips(), this.sort());
    const query = this.search.destination();
    const lang = this.transloco.activeLang();
    const found = this.search
      .trips()
      .filter((trip) => matchesQuery(`${trip.city} ${countryName(trip.country, lang)}`, query));
    return sortTrips(found, this.sort());
  });

  protected readonly minimumBudget = computed(() => this.search.response()?.minimumBudget ?? null);

  protected readonly empty = computed<EmptyState>(() => {
    if (this.view() === 'saved') return 'saved';
    if (this.search.status() === 'idle') return 'idle';
    if (this.search.trips().length > 0) return 'destination';
    return this.minimumBudget() === null ? 'nothing' : 'budget';
  });

  protected readonly unavailable = computed(() => {
    if (this.view() === 'saved') return [];
    const cities = this.search.response()?.unavailable ?? [];
    return REASONS.map((reason) => ({
      reason,
      cities: cities
        .filter((city) => city.reason === reason)
        .map((city) => city.city)
        .join(', '),
    })).filter((group) => group.cities);
  });

  protected open(trip: FoundTrip): void {
    TripDetailsDialog.open(this.dialog, trip);
  }

  protected searchWithBudget(budget: number): void {
    const params = this.search.params();
    if (params) this.search.search({ ...params, budget });
  }
}
