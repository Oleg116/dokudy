import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { TripSearchRequest, TripSearchResponse } from './trip.models';

const SESSION_KEY = 'dokudy.session-id';

@Injectable({ providedIn: 'root' })
export class TripApi {
  private readonly http = inject(HttpClient);
  private readonly sessionId = getSessionId();

  searchTrips(request: TripSearchRequest): Observable<TripSearchResponse> {
    return this.http.post<TripSearchResponse>('/api/trips/search', request, {
      headers: { 'X-Session-Id': this.sessionId },
    });
  }

  trackVisit(): void {
    this.track({ type: 'visit' });
  }

  trackBookingClick(city: string): void {
    this.track({ type: 'bookingClick', city });
  }

  private track(event: { type: 'visit' | 'bookingClick'; city?: string }): void {
    // Statistics must never get in the user's way, so failures are ignored.
    this.http
      .post('/api/events', { ...event, sessionId: this.sessionId })
      .subscribe({ error: () => undefined });
  }
}

/** Random ID for anonymous statistics; lives as long as the browser tab. */
function getSessionId(): string {
  try {
    const existing = sessionStorage.getItem(SESSION_KEY);
    if (existing) return existing;
    const id = crypto.randomUUID();
    sessionStorage.setItem(SESSION_KEY, id);
    return id;
  } catch {
    // Storage can be blocked by browser settings.
    return crypto.randomUUID();
  }
}
