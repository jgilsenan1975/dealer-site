import { Component, input } from '@angular/core';

/** Shows the car's photo, or a neutral placeholder if the dealer hasn't added one yet. */
@Component({
  selector: 'app-car-photo',
  template: `
    @if (src()) {
      <img [src]="src()" [alt]="alt()" loading="lazy" />
    } @else {
      <div class="placeholder" role="img" [attr.aria-label]="alt() + ' (photo coming soon)'">
        <svg viewBox="0 0 64 32" aria-hidden="true"><path d="M6 24h52M10 24l4-9c1-2 3-3 5-3h22c2 0 4 1 5 3l6 9M18 24a4 4 0 1 0 0 .1M46 24a4 4 0 1 0 0 .1" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>
        <span>Photo coming soon</span>
      </div>
    }
  `,
  styles: `
    :host { display: block; aspect-ratio: 4 / 3; background: var(--surface-2); overflow: hidden; }
    img { width: 100%; height: 100%; object-fit: cover; display: block; }
    .placeholder { height: 100%; display: grid; place-content: center; justify-items: center; gap: .5rem; color: var(--muted); font-size: .85rem; }
    svg { width: 96px; }
  `,
})
export class CarPhoto {
  readonly src = input<string | undefined>();
  readonly alt = input('');
}
