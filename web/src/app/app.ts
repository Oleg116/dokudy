import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { TripApi } from './api/trip-api';
import { Hero } from './layout/hero';
import { SiteHeader } from './layout/site-header';
import { SearchForm } from './search/search-form';
import { TripResults, View } from './trips/trip-results';
import { TripSearchParams, TripSearchStore } from './trips/trip-search.store';

@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Hero, SearchForm, SiteHeader, TranslocoDirective, TripResults],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  private readonly store = inject(TripSearchStore);
  private readonly results = viewChild.required('results', { read: ElementRef<HTMLElement> });

  protected readonly view = signal<View>('explore');

  constructor() {
    const api = inject(TripApi);
    afterNextRender(() => api.trackVisit());
  }

  protected search(params: TripSearchParams): void {
    this.view.set('explore');
    this.store.search(params);
  }

  protected navigate(view: View): void {
    this.view.set(view);
    if (view === 'saved') this.results().nativeElement.scrollIntoView({ block: 'start' });
    else window.scrollTo({ top: 0 });
  }
}
