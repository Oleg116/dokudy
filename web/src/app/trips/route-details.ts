import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoCurrencyPipe, TranslocoDatePipe } from '@jsverse/transloco-locale';
import { LegMode, TripRoute } from '../api/trip.models';
import { IconName } from '../shared/icons';
import { durationParts, wallClock } from '../shared/time';

const MODE_ICONS: Record<LegMode, IconName> = {
  walk: 'walk',
  local: 'bus',
  bus: 'bus',
  train: 'train',
};

/** One way of the trip, leg by leg. */
@Component({
  selector: 'app-route-details',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIcon, TranslocoCurrencyPipe, TranslocoDatePipe, TranslocoDirective],
  templateUrl: './route-details.html',
  styleUrl: './route-details.scss',
})
export class RouteDetails {
  readonly heading = input.required<string>();
  readonly route = input.required<TripRoute>();

  protected readonly crossesBorder = computed(() => this.route().legs.some((leg) => leg.border));
  protected readonly icons = MODE_ICONS;
  protected readonly parts = durationParts;
  protected readonly wallClock = wallClock;
}
