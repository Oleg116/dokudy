import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoCurrencyPipe, TranslocoDatePipe } from '@jsverse/transloco-locale';
import { LegMode, TripRoute } from '../api/trip.models';
import { IconName } from '../shared/icons';
import { calendarDay, durationParts, wallClock } from '../shared/time';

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
  /** Both stops of every leg; newDay is set when the day differs from the time shown before. */
  protected readonly stops = computed(() => {
    let day = calendarDay(this.route().departure);
    const toStop = (time: string, name: string) => {
      const newDay = calendarDay(time) !== day;
      day = calendarDay(time);
      return { time, name, newDay };
    };
    return this.route().legs.map((leg) => [
      toStop(leg.departure, leg.from),
      toStop(leg.arrival, leg.to),
    ]);
  });
  protected readonly icons = MODE_ICONS;
  protected readonly parts = durationParts;
  protected readonly wallClock = wallClock;
}
