import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA,
  MatDialog,
  MatDialogClose,
  MatDialogTitle,
} from '@angular/material/dialog';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoCurrencyPipe, TranslocoDatePipe } from '@jsverse/transloco-locale';
import { TripApi } from '../api/trip-api';
import { kyivToday } from '../shared/calendar-date';
import { CountryNamePipe } from '../shared/country-name';
import { wallClock } from '../shared/time';
import { ArrivalNoteLine } from './arrival-note';
import { CityCover } from './city-cover';
import { FoundTrip, isOutdated } from './found-trip';
import { RouteDetails } from './route-details';
import { SavedTripsStore } from './saved-trips.store';

@Component({
  selector: 'app-trip-details-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ArrivalNoteLine,
    CityCover,
    CountryNamePipe,
    MatButton,
    MatDialogClose,
    MatDialogTitle,
    MatIcon,
    RouteDetails,
    TranslocoCurrencyPipe,
    TranslocoDatePipe,
    TranslocoDirective,
  ],
  templateUrl: './trip-details-dialog.html',
  styleUrl: './trip-details-dialog.scss',
})
export class TripDetailsDialog {
  private readonly api = inject(TripApi);

  protected readonly trip = inject<FoundTrip>(MAT_DIALOG_DATA);
  protected readonly savedTrips = inject(SavedTripsStore);
  protected readonly outdated = isOutdated(this.trip, kyivToday());
  protected readonly wallClock = wallClock;
  protected readonly costs = ['transport', 'stay', 'daily'] as const;

  static open(dialog: MatDialog, trip: FoundTrip): void {
    dialog.open(TripDetailsDialog, {
      data: trip,
      width: '540px',
      maxWidth: 'calc(100vw - 2rem)',
      maxHeight: '90dvh',
      autoFocus: 'dialog',
      backdropClass: ['cdk-overlay-dark-backdrop', 'trip-dialog-backdrop'],
    });
  }

  protected trackBooking(): void {
    this.api.trackBookingClick(this.trip.citySlug);
  }
}
