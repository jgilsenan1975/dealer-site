import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, of, shareReplay } from 'rxjs';
import { API_BASE } from './api-base';

export interface Vehicle {
  id: string;
  make: string;
  model: string;
  variant: string;
  year: number | null;
  price: number | null;
  mileage: number | null;
  fuel: string;
  transmission: string;
  colour: string;
  description: string;
  photoUrls: string[];
  status: string;
  title: string;
}

export interface DealerProfile {
  name: string;
  phone: string;
  email: string;
  address: string;
  openingHours: string;
  extraInfo: string;
}

export interface GoogleReview {
  authorName: string;
  authorUrl: string;
  authorPhotoUrl: string;
  rating: number;
  text: string;
  relativeTime: string;
  publishTime: string | null;
}

export interface GoogleReviews {
  placeName: string;
  rating: number | null;
  totalReviews: number;
  reviewsUrl: string;
  writeReviewUrl: string;
  reviews: GoogleReview[];
}

export interface ChatMessage {
  role: 'user' | 'assistant';
  content: string;
}

export interface ChatResponse {
  reply: string;
  leadCaptured: boolean;
}

export interface LeadForm {
  name: string;
  phone: string;
  email: string;
  vehicleId: string;
  enquiryType: 'enquiry' | 'viewing';
  preferredTime: string;
  message: string;
  website: string; // honeypot, must stay empty
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly api = `${API_BASE}/api`;

  readonly stock$: Observable<Vehicle[]> = this.http.get<Vehicle[]>(`${this.api}/stock`).pipe(shareReplay(1));
  /** Null when reviews aren't set up (204) or Google is unavailable; the section then stays hidden. */
  readonly reviews$: Observable<GoogleReviews | null> = this.http
    .get<GoogleReviews | null>(`${this.api}/reviews`)
    .pipe(catchError(() => of(null)), shareReplay(1));
  readonly dealer$: Observable<DealerProfile> = this.http.get<DealerProfile>(`${this.api}/dealer`).pipe(shareReplay(1));

  chat(messages: ChatMessage[]): Observable<ChatResponse> {
    return this.http.post<ChatResponse>(`${this.api}/chat`, { messages });
  }

  submitLead(form: LeadForm): Observable<{ ok: boolean }> {
    return this.http.post<{ ok: boolean }>(`${this.api}/lead`, form);
  }
}
