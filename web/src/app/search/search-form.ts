import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatAutocomplete, MatAutocompleteTrigger } from '@angular/material/autocomplete';
import { MatButton } from '@angular/material/button';
import { MatError, MatFormField, MatPrefix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { TranslocoDatePipe } from '@jsverse/transloco-locale';
import { Destination, Origin } from '../api/trip.models';
import {
  fromLocalDate,
  kyivToday,
  nextWeekend,
  thisWeekend,
  toLocalDate,
} from '../shared/calendar-date';
import { CountryNamePipe, countryName } from '../shared/country-name';
import { matchesQuery, normalize } from '../shared/text-match';
import { wallClock } from '../shared/time';
import { TripSearchParams, TripSearchStore } from '../trips/trip-search.store';
import { DateField } from './date-field';

const DEFAULT_BUDGET = 25_000;
const MAX_BUDGET = 1_000_000;
const MAX_PEOPLE = 8;
const WEEKEND_NIGHTS = 2;

type When = 'thisWeekend' | 'nextWeekend' | 'customDate';

@Component({
  selector: 'app-search-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DateField,
    CountryNamePipe,
    MatAutocomplete,
    MatAutocompleteTrigger,
    MatButton,
    MatError,
    MatFormField,
    MatIcon,
    MatInput,
    MatOption,
    MatPrefix,
    MatSelect,
    ReactiveFormsModule,
    TranslocoDatePipe,
    TranslocoDirective,
  ],
  templateUrl: './search-form.html',
  styleUrl: './search-form.scss',
})
export class SearchForm {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly transloco = inject(TranslocoService);
  private readonly store = inject(TripSearchStore);

  readonly search = output<TripSearchParams>();

  protected readonly origins = httpResource<Origin[]>(() => '/api/origins', { defaultValue: [] });
  protected readonly destinations = httpResource<Destination[]>(() => '/api/destinations', {
    defaultValue: [],
  });
  protected readonly peopleOptions = Array.from({ length: MAX_PEOPLE }, (_, i) => i + 1);
  protected readonly nightsOptions = [1, 2, 3, 4, 5, 6, 7, 10, 14];

  private readonly today = signal(kyivToday());
  protected readonly minDate = computed(() => toLocalDate(this.today()));
  protected readonly weekends = computed<{ when: When; checkIn: string }[]>(() => {
    const current = thisWeekend(this.today());
    const next = { when: 'nextWeekend', checkIn: nextWeekend(this.today()) } as const;
    return current ? [{ when: 'thisWeekend', checkIn: current }, next] : [next];
  });
  protected readonly wallClock = wallClock;

  protected readonly form = this.fb.group({
    budget: this.fb.control<number | null>(DEFAULT_BUDGET, [
      Validators.required,
      Validators.min(1),
      Validators.max(MAX_BUDGET),
      Validators.pattern(/^\d+$/),
    ]),
    origin: this.fb.control<Origin | null>(null, Validators.required),
    // A city from the list, or the text typed so far. Enabled once the list has loaded.
    destination: this.fb.control<Destination | string>(
      { value: '', disabled: true },
      ({ value }) => (this.findDestination(value) === undefined ? { unknown: true } : null),
    ),
    when: this.fb.control<When>('nextWeekend'),
    // Enabled only for a custom date, so that it does not block other searches.
    date: this.fb.control<Date | null>({ value: null, disabled: true }, [
      Validators.required,
      (control) => this.notInPast(control),
    ]),
    people: 1,
    nights: this.fb.control<number | null>(WEEKEND_NIGHTS),
  });

  private readonly when = toSignal(this.form.controls.when.valueChanges, {
    initialValue: this.form.controls.when.value,
  });
  protected readonly customDate = computed(() => this.when() === 'customDate');

  private readonly date = toSignal(this.form.controls.date.valueChanges, { initialValue: null });
  private readonly checkIn = computed(() => {
    const when = this.when();
    if (when === 'customDate') return this.date() && fromLocalDate(this.date()!);
    return this.weekends().find((weekend) => weekend.when === when)?.checkIn ?? null;
  });
  /** Hidden as soon as the user picks another date. */
  protected readonly checkInError = computed(() =>
    this.store.params()?.checkIn === this.checkIn() ? this.store.checkInError() : null,
  );
  private readonly whenSelect = viewChild('when', { read: MatSelect });

  private readonly origin = toSignal(this.form.controls.origin.valueChanges, {
    initialValue: null,
  });
  private readonly typedDestination = toSignal(this.form.controls.destination.valueChanges, {
    initialValue: '',
  });
  private readonly cities = computed(() =>
    this.destinations.hasValue()
      ? this.destinations.value().filter((city) => city.slug !== this.origin()?.slug)
      : [],
  );
  protected readonly suggestions = computed(() => {
    const typed = this.typedDestination();
    if (typeof typed !== 'string') return this.cities();
    const lang = this.transloco.activeLang();
    return this.cities().filter((city) =>
      matchesQuery(`${city.name} ${countryName(city.country, lang)}`, typed),
    );
  });

  constructor() {
    const { budget, when, date, nights, origin, destination } = this.form.controls;
    // The city of departure cannot be the destination.
    origin.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => destination.updateValueAndValidity());
    when.valueChanges.pipe(takeUntilDestroyed()).subscribe((value) => {
      if (value === 'customDate') {
        date.enable();
      } else {
        date.disable();
        nights.setValue(WEEKEND_NIGHTS);
      }
    });

    effect(() => {
      const first = this.origins.hasValue() ? this.origins.value()[0] : undefined;
      if (first && !origin.value) origin.setValue(first);
    });
    effect(() => {
      if (this.destinations.hasValue() && this.destinations.value().length > 0)
        destination.enable();
    });
    // A search can also start outside the form, with the budget suggested in the results.
    effect(() => {
      const params = this.store.params();
      if (params) budget.setValue(params.budget);
    });
    // On a phone the date can be out of sight when the answer arrives.
    effect(() => {
      if (this.checkInError()) this.whenSelect()?.focus();
    });
  }

  protected submit(): void {
    this.refreshToday();
    const { budget, origin, people, nights, destination: typed } = this.form.getRawValue();
    const checkIn = this.checkIn();
    const destination = this.findDestination(typed);
    if (
      this.form.invalid ||
      budget === null ||
      origin === null ||
      checkIn === null ||
      destination === undefined
    ) {
      this.form.markAllAsTouched();
      return;
    }
    this.search.emit({ budget, origin, destination, people, nights, checkIn });
  }

  /** The page may have been open since yesterday, when other dates were available. */
  private refreshToday(): void {
    this.today.set(kyivToday());
    const { when, date, nights } = this.form.controls;
    if (when.value === 'thisWeekend' && !thisWeekend(this.today())) {
      const chosenNights = nights.value;
      when.setValue('nextWeekend');
      nights.setValue(chosenNights);
    }
    if (date.enabled) date.updateValueAndValidity();
  }

  /** Null means anywhere; undefined means that the text is not a city from the list. */
  private findDestination(value: Destination | string): Destination | null | undefined {
    if (typeof value !== 'string') return this.cities().find((city) => city.slug === value.slug);
    if (!value.trim()) return null;
    return this.cities().find((city) => normalize(city.name) === normalize(value));
  }

  private notInPast({ value }: AbstractControl<Date | null>): ValidationErrors | null {
    return value && fromLocalDate(value) < this.today() ? { past: true } : null;
  }

  protected cityName(value: Destination | string | null): string {
    return typeof value === 'string' ? value : (value?.name ?? '');
  }
}
