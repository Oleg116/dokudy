import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import uk from '../../../public/i18n/uk.json';
import { TripRoute } from '../api/trip.models';
import { provideI18n } from '../i18n/provide-i18n';
import { createTrip } from '../testing/trips';
import { RouteDetails } from './route-details';

/** Times of a route with the given legs, as the page shows them. */
async function times(legs: [departure: string, arrival: string][]): Promise<string[]> {
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting(), provideI18n()],
  });
  const { outbound } = createTrip();
  const route: TripRoute = {
    ...outbound,
    departure: legs[0][0],
    arrival: legs.at(-1)![1],
    legs: legs.map(([departure, arrival]) => ({ ...outbound.legs[0], departure, arrival })),
  };
  const fixture = TestBed.createComponent(RouteDetails);
  fixture.componentRef.setInput('heading', 'Дорога назад');
  fixture.componentRef.setInput('route', route);
  fixture.detectChanges();
  TestBed.inject(HttpTestingController).expectOne('/i18n/uk.json').flush(uk);
  await fixture.whenStable();
  const page: HTMLElement = fixture.nativeElement;
  return [...page.querySelectorAll('time')].map((time) => time.textContent!.trim());
}

describe('RouteDetails', () => {
  it('adds the day only where it changes', async () => {
    expect(
      await times([
        ['2027-01-08T20:00:00+02:00', '2027-01-09T00:15:00+02:00'],
        ['2027-01-09T01:00:00+02:00', '2027-01-09T05:00:00+01:00'],
      ]),
    ).toEqual(['20:00', '00:15, 9 січня', '01:00', '05:00']);
  });

  it('marks a leg that leaves on the next day', async () => {
    expect(
      await times([
        ['2027-01-08T20:00:00+02:00', '2027-01-08T23:30:00+02:00'],
        ['2027-01-09T00:10:00+02:00', '2027-01-09T05:00:00+02:00'],
      ]),
    ).toEqual(['20:00', '23:30', '00:10, 9 січня', '05:00']);
  });

  it('uses the local day of each stop', async () => {
    // Half past midnight in Kyiv is still the day before in Poland.
    expect(await times([['2027-01-09T00:10:00+02:00', '2027-01-08T23:50:00+01:00']])).toEqual([
      '00:10',
      '23:50, 8 січня',
    ]);
  });
});
