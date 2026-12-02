import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ApiService, LeadForm } from './api.service';
import { CarPhoto } from './car-photo';
import { ChatStore } from './chat-store';
import { GbpPipe, MilesPipe } from './format';

@Component({
  selector: 'app-vehicle-detail',
  imports: [RouterLink, FormsModule, CarPhoto, GbpPipe, MilesPipe],
  template: `
    <a routerLink="/" class="back">← All cars</a>

    @if (stock() === undefined) {
      <p class="note">Loading…</p>
    } @else if (!car()) {
      <p class="note">Sorry, this car has been sold or is no longer listed. <a routerLink="/">See our other cars</a>.</p>
    } @else {
      @let c = car()!;
      <div class="layout">
        <div class="gallery">
          <app-car-photo [src]="c.photoUrls[photo()]" [alt]="c.title" />
          @if (c.photoUrls.length > 1) {
            <div class="thumbs">
              @for (url of c.photoUrls; track url; let i = $index) {
                <button type="button" [class.active]="i === photo()" (click)="photo.set(i)" [attr.aria-label]="'Photo ' + (i + 1)">
                  <img [src]="url" alt="" loading="lazy" />
                </button>
              }
            </div>
          }
        </div>

        <div class="info">
          <h1>{{ c.year }} {{ c.make }} {{ c.model }}</h1>
          <p class="variant">{{ c.variant }}</p>
          <p class="price">{{ c.price | gbp }}</p>

          <dl class="specs">
            @if (c.mileage != null) { <div><dt>Mileage</dt><dd>{{ c.mileage | miles }}</dd></div> }
            @if (c.year) { <div><dt>Year</dt><dd>{{ c.year }}</dd></div> }
            @if (c.fuel) { <div><dt>Fuel</dt><dd>{{ c.fuel }}</dd></div> }
            @if (c.transmission) { <div><dt>Gearbox</dt><dd>{{ c.transmission }}</dd></div> }
            @if (c.colour) { <div><dt>Colour</dt><dd>{{ c.colour }}</dd></div> }
          </dl>

          @if (c.description) { <p class="desc">{{ c.description }}</p> }

          <button type="button" class="ask" (click)="askAbout()">Ask our assistant about this car</button>
        </div>
      </div>

      <section class="enquiry" aria-labelledby="enq">
        <h2 id="enq">Book a viewing or ask a question</h2>
        @if (sent()) {
          <p class="success">Thanks, {{ form.name }}! We've received your message and will be in touch shortly.</p>
        } @else {
          <form (ngSubmit)="submit()" #f="ngForm">
            <div class="type">
              <label><input type="radio" name="type" value="viewing" [(ngModel)]="form.enquiryType" /> Book a viewing</label>
              <label><input type="radio" name="type" value="enquiry" [(ngModel)]="form.enquiryType" /> Ask a question</label>
            </div>
            <div class="row">
              <label>Your name <input name="name" [(ngModel)]="form.name" required maxlength="100" autocomplete="name" /></label>
              <label>Phone <input name="phone" [(ngModel)]="form.phone" maxlength="30" autocomplete="tel" inputmode="tel" /></label>
              <label>Email <input name="email" type="email" [(ngModel)]="form.email" maxlength="200" autocomplete="email" /></label>
            </div>
            @if (form.enquiryType === 'viewing') {
              <label>When suits you? <input name="time" [(ngModel)]="form.preferredTime" placeholder="e.g. Saturday morning" maxlength="100" /></label>
            }
            <label>Message (optional) <textarea name="message" rows="3" [(ngModel)]="form.message" maxlength="2000"></textarea></label>
            <!-- Honeypot: hidden from people, catches bots -->
            <input class="hp" name="website" tabindex="-1" autocomplete="off" [(ngModel)]="form.website" aria-hidden="true" />
            @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
            <button type="submit" [disabled]="sending()">{{ sending() ? 'Sending…' : 'Send' }}</button>
            <p class="small">We'll only use your details to reply to this enquiry.</p>
          </form>
        }
      </section>
    }
  `,
  styles: `
    .back { display: inline-block; margin: 1.5rem 0 1rem; color: var(--muted); text-decoration: none; }
    .back:hover { color: var(--ink); }
    .layout { display: grid; gap: 2rem; grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr); align-items: start; }
    @media (max-width: 800px) { .layout { grid-template-columns: 1fr; } }
    .gallery app-car-photo { border-radius: 14px; }
    .thumbs { display: flex; gap: .5rem; margin-top: .5rem; overflow-x: auto; }
    .thumbs button { padding: 0; border: 2px solid transparent; border-radius: 8px; overflow: hidden; width: 80px; flex: none; cursor: pointer; background: none; }
    .thumbs button.active { border-color: var(--accent); }
    .thumbs img { width: 100%; aspect-ratio: 4/3; object-fit: cover; display: block; }
    h1 { margin: 0; font-size: clamp(1.5rem, 3.5vw, 2rem); line-height: 1.2; }
    .variant { color: var(--muted); margin: .2rem 0 .8rem; }
    .price { font-size: 2rem; font-weight: 700; color: var(--accent-ink); margin: 0 0 1rem; }
    .specs { display: grid; grid-template-columns: repeat(2, 1fr); gap: .6rem 1rem; margin: 0 0 1rem; padding: 1rem; background: var(--surface); border: 1px solid var(--border); border-radius: 12px; }
    .specs dt { font-size: .78rem; color: var(--muted); }
    .specs dd { margin: 0; font-weight: 600; }
    .desc { line-height: 1.6; }
    .ask { width: 100%; padding: .85rem; border-radius: 10px; border: 1px solid var(--accent); background: var(--surface); color: var(--accent-ink); font: inherit; font-weight: 600; cursor: pointer; }
    .ask:hover { background: var(--accent-soft); }
    .enquiry { margin: 2.5rem 0 4rem; padding: 1.5rem; background: var(--surface); border: 1px solid var(--border); border-radius: 14px; max-width: 46rem; }
    .enquiry h2 { margin: 0 0 1rem; font-size: 1.3rem; }
    form { display: grid; gap: .9rem; }
    .type { display: flex; gap: 1.25rem; flex-wrap: wrap; }
    .type label { flex-direction: row; align-items: center; gap: .4rem; font-weight: 500; }
    .row { display: grid; gap: .9rem; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); }
    label { display: flex; flex-direction: column; gap: .3rem; font-size: .9rem; font-weight: 500; }
    input:not([type=radio]), textarea { font: inherit; padding: .6rem .7rem; border: 1px solid var(--border); border-radius: 8px; background: var(--bg); color: var(--ink); }
    input:focus, textarea:focus { outline: 2px solid var(--accent); outline-offset: 1px; }
    button[type=submit] { justify-self: start; padding: .75rem 1.8rem; border: 0; border-radius: 10px; background: var(--accent); color: var(--on-accent); font: inherit; font-weight: 600; cursor: pointer; }
    button[disabled] { opacity: .6; cursor: default; }
    .hp { position: absolute; left: -9999px; width: 1px; height: 1px; opacity: 0; }
    .error { color: var(--danger); margin: 0; }
    .success { color: var(--success); font-weight: 600; margin: 0; }
    .small { color: var(--muted); font-size: .8rem; margin: 0; }
    .note { color: var(--muted); padding: 2rem 0; }
  `,
})
export class VehicleDetail {
  private readonly api = inject(ApiService);
  private readonly chat = inject(ChatStore);
  private readonly title = inject(Title);

  /** Bound from the :id route parameter. */
  readonly id = input.required<string>();

  readonly stock = toSignal(this.api.stock$.pipe(catchError(() => of([]))));
  readonly car = computed(() => this.stock()?.find(c => c.id === this.id()));
  readonly photo = signal(0);
  readonly sending = signal(false);
  readonly sent = signal(false);
  readonly error = signal('');

  form: LeadForm = { name: '', phone: '', email: '', vehicleId: '', enquiryType: 'viewing', preferredTime: '', message: '', website: '' };

  constructor() {
    effect(() => {
      const c = this.car();
      if (c) this.title.setTitle(`${c.title} | Used car for sale`);
      this.photo.set(0);
    });
  }

  askAbout(): void {
    const c = this.car();
    if (c) this.chat.open(`I'm interested in the ${c.title}. Can you tell me more about it?`);
  }

  submit(): void {
    this.error.set('');
    if (!this.form.name.trim()) return this.error.set('Please enter your name.');
    if (!this.form.phone.trim() && !this.form.email.trim()) return this.error.set('Please enter a phone number or email so we can reply.');

    this.sending.set(true);
    this.api.submitLead({ ...this.form, vehicleId: this.id() }).subscribe({
      next: () => { this.sending.set(false); this.sent.set(true); },
      error: err => {
        this.sending.set(false);
        this.error.set(err?.error?.error ?? 'Sorry, something went wrong. Please call us instead.');
      },
    });
  }
}
