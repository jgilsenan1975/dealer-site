import { Component, effect, inject, OnDestroy, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Meta } from '@angular/platform-browser';
import { firstValueFrom } from 'rxjs';
import { AdminApiService, AdminStock, errorMessage } from './admin-api.service';
import { AdminEditor } from './admin-editor';
import { Vehicle } from './api.service';
import { GbpPipe, MilesPipe } from './format';

/** The dealer's stock admin page at /admin: sign in with the admin password, then manage the cars. */
@Component({
  selector: 'app-admin',
  imports: [FormsModule, AdminEditor, GbpPipe, MilesPipe],
  template: `
    @if (!api.token()) {
      <form class="sign-in" (ngSubmit)="signIn()">
        <h1>Stock admin</h1>
        <label>Password
          <input name="password" type="password" [(ngModel)]="password" autocomplete="current-password" required autofocus />
        </label>
        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        <button type="submit" [disabled]="busy() || !password">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
      </form>
    } @else {
      <div class="top">
        <h1>Stock admin</h1>
        <div class="top-actions">
          @if (!editing() && data()?.storageReady) {
            <button type="button" (click)="editing.set('new')">Add a car</button>
          }
          <button type="button" class="secondary" (click)="api.signOut()">Sign out</button>
        </div>
      </div>

      @if (data(); as d) {
        @if (!d.storageReady) {
          <p class="banner warn">Azure storage isn't set up yet, so cars can't be saved. Add the <code>Storage__ConnectionString</code> setting to the Function App.</p>
        } @else if (d.source === 'sheet') {
          <p class="banner">
            The public site is still showing the <strong>Google Sheet</strong>. Cars here go live once the Function App setting
            <code>Stock__Source</code> is set to <code>table</code>.
          </p>
        } @else {
          <p class="banner ok">The public site is showing these cars. Changes appear within about 30 seconds.</p>
        }
      }

      @if (notice()) { <p class="banner ok" role="status">{{ notice() }}</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

      @if (editing(); as e) {
        <app-admin-editor [vehicle]="e === 'new' ? null : e" (saved)="saved($event)" (cancelled)="editing.set(null)" />
      }

      @if (data(); as d) {
        @if (d.vehicles.length) {
          <ul class="cars">
            @for (car of d.vehicles; track car.id) {
              <li [class.sold]="car.status === 'Sold'">
                @if (car.photoUrls[0]) { <img [src]="car.photoUrls[0]" alt="" loading="lazy" /> } @else { <span class="no-photo">No photo</span> }
                <div class="details">
                  <strong>{{ car.title }}</strong>
                  <span class="meta">{{ car.price | gbp }} · {{ car.mileage | miles }} · {{ car.photoUrls.length }} {{ car.photoUrls.length === 1 ? 'photo' : 'photos' }}</span>
                  <span class="status" [attr.data-status]="car.status">{{ car.status }}</span>
                </div>
                <div class="row-actions">
                  <button type="button" (click)="editing.set(car)">Edit</button>
                  <button type="button" class="secondary" (click)="toggleSold(car)" [disabled]="busy()">
                    {{ car.status === 'Sold' ? 'Mark available' : 'Mark sold' }}
                  </button>
                  <button type="button" class="secondary danger" (click)="remove(car)" [disabled]="busy()">Delete</button>
                </div>
              </li>
            }
          </ul>
        } @else if (d.storageReady) {
          <p class="empty">No cars yet. Add one, or copy them all from the Google Sheet below.</p>
        }

        @if (d.storageReady && d.sheetConfigured) {
          <section class="import">
            <h2>Copy from the Google Sheet</h2>
            <p>Copies every car in the sheet into this list. Cars already here with the same Id are overwritten with the sheet's version; others are left alone.</p>
            <button type="button" class="secondary" (click)="importSheet()" [disabled]="busy()">Import from Google Sheet</button>
          </section>
        }
      } @else if (!error()) {
        <p class="empty">Loading…</p>
      }
    }
  `,
  styles: `
    :host { display: block; padding: 1.5rem 0 3rem; }
    h1 { margin: 0; font-size: 1.6rem; }
    .sign-in { max-width: 360px; margin: 3rem auto; display: grid; gap: 1rem; background: var(--surface); border: 1px solid var(--border); border-radius: 14px; padding: 1.5rem; }
    label { display: grid; gap: .3rem; font-weight: 600; }
    input { font: inherit; padding: .6rem .7rem; border: 1px solid var(--border); border-radius: 8px; background: var(--bg); color: var(--ink); }
    .top { display: flex; justify-content: space-between; align-items: center; gap: 1rem; flex-wrap: wrap; margin-bottom: 1rem; }
    .top-actions, .row-actions { display: flex; gap: .5rem; flex-wrap: wrap; }
    button { font: inherit; font-weight: 600; padding: .5rem 1rem; border-radius: 8px; border: 1px solid var(--accent); background: var(--accent); color: var(--on-accent); cursor: pointer; }
    .secondary { background: transparent; color: var(--accent-ink); }
    .danger { color: var(--danger); border-color: var(--danger); }
    button:disabled { opacity: .5; cursor: default; }
    .banner { padding: .75rem 1rem; border-radius: 10px; background: var(--accent-soft); margin: 0 0 1rem; }
    .banner.warn { background: color-mix(in srgb, var(--danger) 14%, transparent); }
    .banner.ok { background: color-mix(in srgb, var(--success) 14%, transparent); }
    code { font-size: .9em; }
    .error { color: var(--danger); }
    .empty { color: var(--muted); }
    .cars { list-style: none; padding: 0; margin: 0; display: grid; gap: .7rem; }
    .cars li { display: grid; grid-template-columns: 96px 1fr auto; gap: 1rem; align-items: center; background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: .6rem; }
    .cars li.sold { opacity: .65; }
    .cars img, .no-photo { width: 96px; aspect-ratio: 4 / 3; object-fit: cover; border-radius: 8px; background: var(--surface-2); display: grid; place-content: center; color: var(--muted); font-size: .75rem; }
    .details { display: grid; gap: .15rem; min-width: 0; }
    .meta { color: var(--muted); font-size: .9rem; }
    .status { justify-self: start; font-size: .8rem; font-weight: 700; padding: .1rem .5rem; border-radius: 999px; background: color-mix(in srgb, var(--success) 18%, transparent); }
    .status[data-status='Reserved'] { background: color-mix(in srgb, #e7a300 25%, transparent); }
    .status[data-status='Sold'] { background: var(--surface-2); }
    @media (max-width: 640px) {
      .cars li { grid-template-columns: 80px 1fr; }
      .cars img, .no-photo { width: 80px; }
      .row-actions { grid-column: 1 / -1; }
    }
    .import { margin-top: 2.5rem; padding-top: 1.5rem; border-top: 1px solid var(--border); }
    .import h2 { font-size: 1.15rem; margin: 0 0 .4rem; }
    .import p { color: var(--muted); margin: 0 0 .8rem; }
  `,
})
export class Admin implements OnDestroy {
  protected readonly api = inject(AdminApiService);
  private readonly meta = inject(Meta);

  protected password = '';
  protected readonly data = signal<AdminStock | null>(null);
  protected readonly editing = signal<Vehicle | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');

  constructor() {
    // Keep the admin page out of search results.
    this.meta.updateTag({ name: 'robots', content: 'noindex, nofollow' });
    // Load the cars whenever we become signed in; clear them on sign-out.
    effect(() => {
      if (this.api.token()) void this.load();
      else {
        this.data.set(null);
        this.editing.set(null);
      }
    });
  }

  ngOnDestroy() {
    this.meta.removeTag("name='robots'");
  }

  protected async signIn() {
    this.error.set('');
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.signIn(this.password));
      this.password = '';
    } catch (err) {
      this.error.set(errorMessage(err, "Couldn't sign in."));
    } finally {
      this.busy.set(false);
    }
  }

  protected saved(car: Vehicle) {
    this.editing.set(null);
    this.flash(`Saved ${car.title}.`);
    void this.load();
  }

  protected async toggleSold(car: Vehicle) {
    const { id, title: _title, ...rest } = car;
    await this.run(this.api.update(id, { ...rest, status: car.status === 'Sold' ? 'Available' : 'Sold' }),
      `${car.title} marked ${car.status === 'Sold' ? 'available' : 'sold'}.`);
  }

  protected async remove(car: Vehicle) {
    if (!confirm(`Delete ${car.title}? This can't be undone. (To hide it but keep it, mark it sold instead.)`)) return;
    await this.run(this.api.remove(car.id), `Deleted ${car.title}.`);
  }

  protected async importSheet() {
    if (!confirm('Copy every car from the Google Sheet into this list?')) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const { imported } = await firstValueFrom(this.api.importSheet());
      this.flash(`Imported ${imported} ${imported === 1 ? 'car' : 'cars'} from the Google Sheet.`);
      await this.load();
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }

  private async run(request: ReturnType<AdminApiService['remove']>, success: string) {
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(request);
      this.flash(success);
      await this.load();
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }

  private async load() {
    try {
      this.data.set(await firstValueFrom(this.api.stock()));
    } catch (err) {
      this.error.set(errorMessage(err, "Couldn't load the cars."));
    }
  }

  private flash(message: string) {
    this.notice.set(message);
    setTimeout(() => this.notice() === message && this.notice.set(''), 4000);
  }
}
