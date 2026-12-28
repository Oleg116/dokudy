// Mirrors the OpenAPI document at http://localhost:5080/openapi/v1.json.

export interface Origin {
  slug: string;
  name: string;
}

export interface Destination {
  slug: string;
  name: string;
  /** ISO 3166 country code. */
  country: string;
}

export interface TripSearchRequest {
  budget: number;
  origin: string;
  /** Without it, the API picks the cities. */
  destination?: string;
  people: number;
  /** Nights away from home. Null means the longest affordable trip. */
  nights: number | null;
  /** The day of departure, yyyy-MM-dd. */
  checkIn: string;
}

export interface TripSearchResponse {
  trips: Trip[];
  /** When nothing fits: the cost of the cheapest matching trip. */
  minimumBudget: number | null;
  unavailable: UnavailableCity[];
  datesAssumed: boolean;
}

export type UnavailableReason = 'noAccommodation' | 'noRoute' | 'notEnoughTime' | 'sourceFailed';

export interface UnavailableCity {
  citySlug: string;
  city: string;
  reason: UnavailableReason;
}

export interface Trip {
  citySlug: string;
  city: string;
  /** ISO 3166 country code. */
  country: string;
  /** Nights at the hotel, without any spent on the way there. */
  nights: number;
  /** Hotel check-in, yyyy-MM-dd; can be a day after departure. */
  checkIn: string;
  /** yyyy-MM-dd */
  checkOut: string;
  total: number;
  left: number;
  hotel: string | null;
  breakdown: { transport: CostItem; stay: CostItem; daily: CostItem };
  outbound: TripRoute;
  inbound: TripRoute;
  bookingUrl: string;
  /** The traveller arrives at night, and there is no room until the next day. */
  arrivalNightUnavailable: boolean;
  /** The traveller arrives at night, and only a stay from the next day fits the budget. */
  arrivalNightOverBudget: boolean;
  /** For an arrival at night: the same trip without a room for that night, if it is cheaper. */
  withoutArrivalNight: LaterCheckIn | null;
}

export interface LaterCheckIn {
  /** yyyy-MM-dd */
  checkIn: string;
  nights: number;
  hotel: string | null;
  stay: CostItem;
  total: number;
  left: number;
  bookingUrl: string;
}

export type PriceType = 'estimate' | 'sandbox' | 'live';

export interface CostItem {
  amount: number;
  priceType: PriceType;
  updatedAt: string;
}

export interface TripRoute {
  departure: string;
  arrival: string;
  duration: { scheduledMinutes: number; likelyMinutes: number; worstMinutes: number };
  transfers: number;
  connectionAtRisk: boolean;
  price: number;
  legs: TripLeg[];
}

export type LegMode = 'walk' | 'local' | 'bus' | 'train';

export interface TripLeg {
  mode: LegMode;
  line: string | null;
  operator: string | null;
  from: string;
  to: string;
  departure: string;
  arrival: string;
  durationMinutes: number;
  price: number;
  priceType: PriceType;
  border: BorderCrossing | null;
}

export interface BorderCrossing {
  likelyDelayMinutes: number;
  worstDelayMinutes: number;
  source: 'estimate' | 'nakordoni';
  crossing: string | null;
  updatedAt: string | null;
  sourceUrl: string | null;
}
