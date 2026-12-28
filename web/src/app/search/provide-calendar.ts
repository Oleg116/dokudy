import { inject, Injectable, Provider } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  DateAdapter,
  MAT_DATE_FORMATS,
  MAT_NATIVE_DATE_FORMATS,
  NativeDateAdapter,
} from '@angular/material/core';
import { MatDatepickerIntl } from '@angular/material/datepicker';
import { TranslocoService } from '@jsverse/transloco';
import { TranslocoLocaleService } from '@jsverse/transloco-locale';
import { kyivToday, toLocalDate } from '../shared/calendar-date';

type CalendarLabels = Pick<
  MatDatepickerIntl,
  | 'calendarLabel'
  | 'openCalendarLabel'
  | 'closeCalendarLabel'
  | 'prevMonthLabel'
  | 'nextMonthLabel'
  | 'prevYearLabel'
  | 'nextYearLabel'
  | 'prevMultiYearLabel'
  | 'nextMultiYearLabel'
  | 'switchToMonthViewLabel'
  | 'switchToMultiYearViewLabel'
>;

@Injectable()
class KyivDateAdapter extends NativeDateAdapter {
  constructor() {
    super();
    const locale = inject(TranslocoLocaleService);
    this.setLocale(locale.getLocale());
    locale.localeChanges$.pipe(takeUntilDestroyed()).subscribe((value) => this.setLocale(value));
  }

  /** One letter is not enough in Ukrainian: "П" is both Monday and Friday. */
  override getDayOfWeekNames(style: 'long' | 'short' | 'narrow'): string[] {
    return super.getDayOfWeekNames(style === 'narrow' ? 'short' : style);
  }

  /** The day the calendar highlights. */
  override today(): Date {
    return toLocalDate(kyivToday());
  }
}

@Injectable()
class TranslatedDatepickerIntl extends MatDatepickerIntl {
  constructor() {
    super();
    inject(TranslocoService)
      .selectTranslateObject<CalendarLabels>('calendar')
      .pipe(takeUntilDestroyed())
      .subscribe((labels) => {
        Object.assign(this, labels);
        this.changes.next();
      });
  }
}

/** Material calendar in the active language, with "today" taken from Kyiv. */
export function provideCalendar(): Provider[] {
  return [
    { provide: DateAdapter, useClass: KyivDateAdapter },
    { provide: MAT_DATE_FORMATS, useValue: MAT_NATIVE_DATE_FORMATS },
    { provide: MatDatepickerIntl, useClass: TranslatedDatepickerIntl },
  ];
}
