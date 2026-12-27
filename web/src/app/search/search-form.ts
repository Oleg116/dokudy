import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, effect, inject, output } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatError, MatFormField, MatPrefix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { Origin } from '../api/trip.models';
import { TripSearchParams, TripSearchStore } from '../trips/trip-search.store';

const DEFAULT_BUDGET = 25_000;
const MAX_BUDGET = 1_000_000;
const MAX_PEOPLE = 8;

@Component({
  selector: 'app-search-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButton,
    MatError,
    MatFormField,
    MatIcon,
    MatInput,
    MatOption,
    MatPrefix,
    MatSelect,
    ReactiveFormsModule,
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

  protected readonly form = this.fb.group({
    budget: this.fb.control<number | null>(DEFAULT_BUDGET, [
      Validators.required,
      Validators.min(1),
      Validators.max(MAX_BUDGET),
      Validators.pattern(/^\d+$/),
    ]),
    origin: this.fb.control<Origin | null>(null, Validators.required),
    people: 1,
    nights: this.fb.control<number | null>(null),
  });

  constructor() {
    effect(() => {
      const first = this.origins.hasValue() ? this.origins.value()[0] : undefined;
      const { origin } = this.form.controls;
      if (first && !origin.value) origin.setValue(first);
    });
  }

  protected submit(): void {
    const { budget, origin, people, nights } = this.form.getRawValue();
    if (this.form.invalid || budget === null || origin === null) {
      this.form.markAllAsTouched();
      return;
    }
    this.search.emit({ budget, origin, people, nights });
  }

  protected filterDestination(event: Event): void {
    this.store.destination.set((event.target as HTMLInputElement).value);
  }
}
