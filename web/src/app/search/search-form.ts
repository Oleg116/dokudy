import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatError, MatFormField, MatPrefix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoDatePipe } from '@jsverse/transloco-locale';
import { Origin } from '../api/trip.models';
import {
  fromLocalDate,
  kyivToday,
  nextWeekend,
  thisWeekend,
  toLocalDate,
} from '../shared/calendar-date';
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
  protected readonly store = inject(TripSearchStore);

  readonly search = output<TripSearchParams>();

  protected readonly origins = httpResource<Origin[]>(() => '/api/origins', { defaultValue: [] });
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

  constructor() {
    const { when, date, nights } = this.form.controls;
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
      const { origin } = this.form.controls;
      if (first && !origin.value) origin.setValue(first);
    });
  }

  protected submit(): void {
    this.refreshToday();
    const { budget, origin, people, nights } = this.form.getRawValue();
    const checkIn = this.checkIn();
    if (this.form.invalid || budget === null || origin === null || checkIn === null) {
      this.form.markAllAsTouched();
      return;
    }
    this.search.emit({ budget, origin, people, nights, checkIn });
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

  private checkIn(): string | null {
    const { when, date } = this.form.getRawValue();
    if (when === 'customDate') return date && fromLocalDate(date);
    return this.weekends().find((weekend) => weekend.when === when)?.checkIn ?? null;
  }

  private notInPast({ value }: AbstractControl<Date | null>): ValidationErrors | null {
    return value && fromLocalDate(value) < this.today() ? { past: true } : null;
  }

  protected filterDestination(event: Event): void {
    this.store.destination.set((event.target as HTMLInputElement).value);
  }
}
