import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith } from 'rxjs';
import { ApiService, Vehicle } from './api.service';
import { CarPhoto } from './car-photo';
import { GoogleReviewsSection } from './google-reviews';
import { GbpPipe, MilesPipe } from './format';

type State = { status: 'loading' } | { status: 'error' } | { status: 'ready'; cars: Vehicle[] };
type Sort = 'price-asc' | 'price-desc' | 'year-desc' | 'mileage-asc';

@Component({
  selector: 'app-stock-list',
  imports: [RouterLink, CarPhoto, GbpPipe, GoogleReviewsSection],
  template: `
    <section class="intro">
      <h1>Quality used cars, honestly priced</h1>
      <p>Every car is hand-picked and checked. Ask our assistant anything, or call in for a test drive.</p>
    </section>

    @switch (state().status) {
      @case ('loading') { <p class="note">Loading our cars…</p> }
      @case ('error') { <p class="note">We couldn't load the stock list just now. Please try again shortly.</p> }
      @case ('ready') {
        <div class="toolbar">
          <span>{{ sorted().length }} {{ sorted().length === 1 ? 'car' : 'cars' }} in stock</span>
          <label>
            Sort by
            <select [value]="sort()" (change)="sort.set($any($event.target).value)">
              <option value="price-asc">Price: low to high</option>
              <option value="price-desc">Price: high to low</option>
              <option value="year-desc">Newest first</option>
              <option value="mileage-asc">Lowest mileage</option>
            </select>
          </label>
        </div>

        @if (sorted().length === 0) {
          <p class="note">We have fantastic new stock coming in. Give us a call to hear what's coming in.</p>
        }

        <ul class="grid">
          @for (car of sorted(); track car.id) {
            <li>
              <a class="card" [routerLink]="['/cars', car.id]">
                <app-car-photo [src]="car.photoUrls[0]" [alt]="car.title" />
                <div class="body">
                  <h2>{{ car.year }} {{ car.make }} {{ car.model }}</h2>
                  <p class="variant">{{ car.variant }}</p>
                  <p class="specs">
                    @for (s of specs(car); track $index) { <span>{{ s }}</span> }
                  </p>
                  <p class="price">{{ car.price | gbp }}</p>
                </div>
              </a>
            </li>
          }
        </ul>
      }
    }

    <app-google-reviews />
  `,
  styles: `
    .intro { padding: 2.5rem 0 1.5rem; max-width: 40rem; }
    .intro h1 { font-size: clamp(1.7rem, 4vw, 2.4rem); line-height: 1.15; margin: 0 0 .6rem; }
    .intro p { color: var(--muted); margin: 0; font-size: 1.05rem; }
    .toolbar { display: flex; justify-content: space-between; align-items: center; gap: 1rem; flex-wrap: wrap; margin: 1rem 0; color: var(--muted); }
    .toolbar label { display: flex; gap: .5rem; align-items: center; }
    select { font: inherit; padding: .4rem .6rem; border: 1px solid var(--border); border-radius: 8px; background: var(--surface); color: var(--ink); }
    .grid { list-style: none; padding: 0; margin: 0 0 3rem; display: grid; gap: 1.25rem; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); }
    .card { display: block; background: var(--surface); border: 1px solid var(--border); border-radius: 14px; overflow: hidden; color: inherit; text-decoration: none; transition: border-color .15s, transform .15s; }
    .card:hover, .card:focus-visible { border-color: var(--accent); transform: translateY(-2px); }
    .body { padding: 1rem 1.1rem 1.2rem; }
    h2 { font-size: 1.1rem; margin: 0; }
    .variant { margin: .15rem 0 .6rem; color: var(--muted); font-size: .92rem; }
    .specs { display: flex; flex-wrap: wrap; gap: .35rem; margin: 0 0 .9rem; }
    .specs span { font-size: .8rem; padding: .2rem .5rem; background: var(--surface-2); border-radius: 999px; }
    .price { font-size: 1.35rem; font-weight: 700; margin: 0; color: var(--accent-ink); }
    .note { color: var(--muted); padding: 2rem 0; }
  `,
})
export class StockList {
  private readonly api = inject(ApiService);

  readonly sort = signal<Sort>('price-asc');

  readonly state = toSignal(
    this.api.stock$.pipe(
      map((cars): State => ({ status: 'ready', cars })),
      catchError(() => of<State>({ status: 'error' })),
      startWith<State>({ status: 'loading' }),
    ),
    { initialValue: { status: 'loading' } as State },
  );

  readonly sorted = computed(() => {
    const s = this.state();
    if (s.status !== 'ready') return [];
    const cars = [...s.cars];
    const by = (f: (c: Vehicle) => number | null, dir: 1 | -1) =>
      cars.sort((a, b) => {
        const x = f(a), y = f(b);
        if (x == null) return y == null ? 0 : 1; // cars missing a value go last
        if (y == null) return -1;
        return (x - y) * dir;
      });
    switch (this.sort()) {
      case 'price-desc': return by(c => c.price, -1);
      case 'year-desc': return by(c => c.year, -1);
      case 'mileage-asc': return by(c => c.mileage, 1);
      default: return by(c => c.price, 1);
    }
  });

  specs(car: Vehicle): string[] {
    const miles = new MilesPipe().transform(car.mileage);
    return [miles, car.fuel, car.transmission].filter(Boolean);
  }
}
