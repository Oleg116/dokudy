import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoCurrencyPipe, TranslocoDatePipe } from '@jsverse/transloco-locale';
import { kyivToday } from '../shared/calendar-date';
import { CountryNamePipe } from '../shared/country-name';
import { wallClock } from '../shared/time';
import { ArrivalNoteLine } from './arrival-note';
import { CityCover } from './city-cover';
import { FoundTrip, isOutdated } from './found-trip';

@Component({
  selector: 'app-trip-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ArrivalNoteLine,
    CityCover,
    CountryNamePipe,
    MatButton,
    MatIcon,
    TranslocoCurrencyPipe,
    TranslocoDatePipe,
    TranslocoDirective,
  ],
  templateUrl: './trip-card.html',
  styleUrl: './trip-card.scss',
})
export class TripCard {
  readonly trip = input.required<FoundTrip>();
  readonly saved = input.required<boolean>();

  readonly toggleSaved = output<void>();
  readonly open = output<void>();

  protected readonly outdated = computed(() => isOutdated(this.trip(), kyivToday()));
  protected readonly wallClock = wallClock;
}
