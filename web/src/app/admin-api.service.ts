import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { API_BASE } from './api-base';
import { Vehicle } from './api.service';

/** What the admin form sends: a car without the fields the API works out itself. */
export type VehicleInput = Omit<Vehicle, 'id' | 'title'>;

export interface AdminStock {
  /** Which stock the public site is showing: the Google Sheet, or the cars edited here. */
  source: 'sheet' | 'table';
  storageReady: boolean;
  sheetConfigured: boolean;
  vehicles: Vehicle[];
}

const TOKEN_KEY = 'dealer-admin-session';

/** The admin page's calls. Keeps the session token (never the password) for this browser tab only. */
@Injectable({ providedIn: 'root' })
export class AdminApiService {
  private readonly http = inject(HttpClient);
  private readonly api = `${API_BASE}/api/manage`;

  readonly token = signal<string | null>(readToken());

  signIn(password: string): Observable<{ token: string; expiresAt: string }> {
    return this.http.post<{ token: string; expiresAt: string }>(`${this.api}/login`, { password }).pipe(
      tap(r => this.setToken(r.token)),
    );
  }

  signOut() {
    this.setToken(null);
  }

  stock(): Observable<AdminStock> {
    return this.http.get<AdminStock>(`${this.api}/stock`, { headers: this.headers() }).pipe(this.watchSession());
  }

  create(car: VehicleInput): Observable<Vehicle> {
    return this.http.post<Vehicle>(`${this.api}/stock`, car, { headers: this.headers() }).pipe(this.watchSession());
  }

  update(id: string, car: VehicleInput): Observable<Vehicle> {
    return this.http.put<Vehicle>(`${this.api}/stock/${encodeURIComponent(id)}`, car, { headers: this.headers() }).pipe(this.watchSession());
  }

  remove(id: string): Observable<unknown> {
    return this.http.delete(`${this.api}/stock/${encodeURIComponent(id)}`, { headers: this.headers() }).pipe(this.watchSession());
  }

  uploadPhoto(photo: Blob): Observable<{ url: string }> {
    const headers = this.headers().set('Content-Type', photo.type || 'application/octet-stream');
    return this.http.post<{ url: string }>(`${this.api}/photos`, photo, { headers }).pipe(this.watchSession());
  }

  importSheet(): Observable<{ imported: number }> {
    return this.http.post<{ imported: number }>(`${this.api}/import-sheet`, null, { headers: this.headers() }).pipe(this.watchSession());
  }

  private headers(): HttpHeaders {
    return new HttpHeaders({ Authorization: `Bearer ${this.token() ?? ''}` });
  }

  /** Sends the user back to the sign-in box when the session has expired. */
  private watchSession<T>() {
    return tap<T>({
      error: (err: unknown) => {
        if (err instanceof HttpErrorResponse && err.status === 401) this.setToken(null);
      },
    });
  }

  private setToken(token: string | null) {
    this.token.set(token);
    try {
      if (token) sessionStorage.setItem(TOKEN_KEY, token);
      else sessionStorage.removeItem(TOKEN_KEY);
    } catch {
      // Storage blocked (e.g. private browsing): the session just won't survive a refresh.
    }
  }
}

function readToken(): string | null {
  try {
    return sessionStorage.getItem(TOKEN_KEY);
  } catch {
    return null;
  }
}

/** The API's own error message, or a fallback. */
export function errorMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (err instanceof HttpErrorResponse) {
    if (typeof err.error?.error === 'string') return err.error.error;
    if (err.status === 0) return "Couldn't reach the server. Check your connection and try again.";
  } else if (err instanceof Error) {
    return err.message;
  }
  return fallback;
}
