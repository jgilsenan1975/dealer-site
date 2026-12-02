import { Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ApiService, GoogleReview } from './api.service';

/**
 * The dealer's Google rating and recent reviews. Hidden entirely when reviews
 * aren't configured or Google can't be reached.
 */
@Component({
  selector: 'app-google-reviews',
  template: `
    @if (reviews(); as r) {
      <section class="reviews" aria-labelledby="reviews-heading">
        <div class="head">
          <div>
            <h2 id="reviews-heading">What our customers say</h2>
            @if (r.rating != null) {
              <p class="summary">
                <span class="score">{{ r.rating.toFixed(1) }}</span>
                <span class="stars" [attr.aria-label]="r.rating.toFixed(1) + ' out of 5 stars'">{{ stars(r.rating) }}</span>
                <span class="count">from {{ r.totalReviews }} Google {{ r.totalReviews === 1 ? 'review' : 'reviews' }}</span>
              </p>
            }
          </div>
          <div class="links">
            @if (r.reviewsUrl) {
              <a [href]="r.reviewsUrl" target="_blank" rel="noopener">Read all reviews</a>
            }
            <a class="button" [href]="r.writeReviewUrl" target="_blank" rel="noopener">Leave a review</a>
          </div>
        </div>

        @if (r.reviews.length) {
          <ul class="list">
            @for (review of r.reviews; track $index) {
              <li class="card">
                <div class="author">
                  @if (review.authorPhotoUrl) {
                    <img [src]="review.authorPhotoUrl" alt="" width="40" height="40" referrerpolicy="no-referrer" loading="lazy" />
                  } @else {
                    <span class="initial" aria-hidden="true">{{ review.authorName.charAt(0) }}</span>
                  }
                  <div>
                    @if (review.authorUrl) {
                      <a class="name" [href]="review.authorUrl" target="_blank" rel="noopener">{{ review.authorName }}</a>
                    } @else {
                      <span class="name">{{ review.authorName }}</span>
                    }
                    <span class="when">{{ review.relativeTime }}</span>
                  </div>
                </div>
                <p class="stars small" [attr.aria-label]="review.rating + ' out of 5 stars'">{{ stars(review.rating) }}</p>
                @if (review.text) {
                  <p class="text" [class.open]="expanded().has($index)">{{ review.text }}</p>
                  @if (review.text.length > 220) {
                    <button type="button" class="more" (click)="toggle($index)">
                      {{ expanded().has($index) ? 'Show less' : 'Read more' }}
                    </button>
                  }
                }
              </li>
            }
          </ul>
        }

        <p class="attribution">Reviews from Google Maps</p>
      </section>
    }
  `,
  styles: `
    .reviews { margin: 1rem 0 3rem; padding-top: 2rem; border-top: 1px solid var(--border); }
    .head { display: flex; justify-content: space-between; align-items: flex-end; gap: 1rem; flex-wrap: wrap; margin-bottom: 1.25rem; }
    h2 { font-size: 1.5rem; margin: 0 0 .4rem; }
    .summary { display: flex; align-items: baseline; gap: .5rem; flex-wrap: wrap; margin: 0; }
    .score { font-size: 1.6rem; font-weight: 800; }
    .stars { color: #e7a300; letter-spacing: .05em; font-size: 1.15rem; }
    .stars.small { font-size: .95rem; margin: .6rem 0 .4rem; }
    .count { color: var(--muted); }
    .links { display: flex; gap: 1rem; align-items: center; flex-wrap: wrap; }
    .button { background: var(--accent); color: var(--on-accent); padding: .55rem 1rem; border-radius: 8px; text-decoration: none; font-weight: 600; }
    .list { list-style: none; padding: 0; margin: 0; display: grid; gap: 1rem; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); }
    .card { background: var(--surface); border: 1px solid var(--border); border-radius: 14px; padding: 1rem 1.1rem; }
    .author { display: flex; gap: .7rem; align-items: center; }
    .author img, .initial { width: 40px; height: 40px; border-radius: 50%; flex: none; }
    .initial { display: grid; place-content: center; background: var(--accent-soft); color: var(--accent-ink); font-weight: 700; }
    .name { display: block; font-weight: 600; color: var(--ink); text-decoration: none; }
    a.name:hover { text-decoration: underline; }
    .when { display: block; color: var(--muted); font-size: .85rem; }
    .text { margin: 0; line-height: 1.5; white-space: pre-line; display: -webkit-box; -webkit-line-clamp: 5; -webkit-box-orient: vertical; overflow: hidden; }
    .text.open { display: block; }
    .more { background: none; border: 0; padding: 0; margin-top: .4rem; color: var(--accent-ink); font: inherit; cursor: pointer; text-decoration: underline; }
    .attribution { color: var(--muted); font-size: .8rem; margin: 1rem 0 0; }
  `,
})
export class GoogleReviewsSection {
  protected readonly reviews = toSignal(inject(ApiService).reviews$);
  protected readonly expanded = signal(new Set<number>());

  protected stars(rating: number): string {
    const full = Math.round(Math.max(0, Math.min(5, rating)));
    return '★'.repeat(full) + '☆'.repeat(5 - full);
  }

  protected toggle(i: number) {
    this.expanded.update(s => {
      const next = new Set(s);
      if (!next.delete(i)) next.add(i);
      return next;
    });
  }
}
