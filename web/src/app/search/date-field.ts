import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { ErrorStateMatcher } from '@angular/material/core';
import {
  MatDatepicker,
  MatDatepickerInput,
  MatDatepickerToggle,
  MatDatepickerToggleIcon,
} from '@angular/material/datepicker';
import { MatError, MatFormField, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';
import { provideCalendar } from './provide-calendar';

/** Separate from the form so that the calendar's code is loaded only when it is needed. */
@Component({
  selector: 'app-date-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatDatepicker,
    MatDatepickerInput,
    MatDatepickerToggle,
    MatDatepickerToggleIcon,
    MatError,
    MatFormField,
    MatIcon,
    MatInput,
    MatSuffix,
    ReactiveFormsModule,
    TranslocoDirective,
  ],
  providers: [provideCalendar()],
  templateUrl: './date-field.html',
  styleUrl: './date-field.scss',
})
export class DateField {
  readonly control = input.required<FormControl<Date | null>>();
  readonly min = input.required<Date>();

  protected readonly open = signal(false);
  /** Opening the calendar takes the focus from the field, which is not a mistake yet. */
  protected readonly errorState: ErrorStateMatcher = {
    isErrorState: (control) => !!control?.invalid && control.touched && !this.open(),
  };
}
