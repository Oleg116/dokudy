import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoCurrencyPipe } from '@jsverse/transloco-locale';
import { CityCover } from './city-cover';
import { FoundTrip } from './found-trip';

@Component({
  selector: 'app-trip-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CityCover, MatButton, MatIcon, TranslocoCurrencyPipe, TranslocoDirective],
  templateUrl: './trip-card.html',
  styleUrl: './trip-card.scss',
})
export class TripCard {
  readonly trip = input.required<FoundTrip>();
  readonly saved = input.required<boolean>();

  readonly toggleSaved = output<void>();
  readonly open = output<void>();
}
