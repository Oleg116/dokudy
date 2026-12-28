import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';
import { TranslocoDirective } from '@jsverse/transloco';
import { TranslocoDatePipe } from '@jsverse/transloco-locale';
import { wallClock } from '../shared/time';
import { arrivalNote, FoundTrip, likelyArrival } from './found-trip';

/** Tells about an arrival at night or a night on the way; empty for other trips. */
@Component({
  selector: 'app-arrival-note',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIcon, TranslocoDatePipe, TranslocoDirective],
  templateUrl: './arrival-note.html',
  styleUrl: './arrival-note.scss',
})
export class ArrivalNoteLine {
  readonly trip = input.required<FoundTrip>();

  protected readonly note = computed(() => arrivalNote(this.trip()));
  /** There will be nowhere to sleep until check-in. */
  protected readonly noRoom = computed(
    () => this.note() === 'nightUnavailable' || this.note() === 'nightOverBudget',
  );
  /** Unknown for a saved trip, whose border delays are not stored. */
  protected readonly arrival = computed(() =>
    this.trip().borderDelaysRemoved ? null : likelyArrival(this.trip().outbound),
  );
  protected readonly wallClock = wallClock;
}
