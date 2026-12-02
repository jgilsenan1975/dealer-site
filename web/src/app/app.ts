import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, RouterOutlet } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ApiService } from './api.service';
import { ChatWidget } from './chat-widget';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, ChatWidget],
  template: `
    <header class="site-header">
      <div class="wrap bar">
        <a routerLink="/" class="brand">{{ dealer()?.name ?? '' }}</a>
        @if (dealer()?.phone; as phone) {
          <a class="phone" [href]="'tel:' + phone.replaceAll(' ', '')">Call<span class="num"> {{ phone }}</span></a>
        }
      </div>
    </header>

    <main class="wrap">
      <router-outlet />
    </main>

    <footer class="site-footer">
      <div class="wrap cols">
        @if (dealer(); as d) {
          <div><strong>{{ d.name }}</strong><br />{{ d.address }}</div>
          <div><strong>Opening hours</strong><br />{{ d.openingHours }}</div>
          <div><strong>Contact</strong><br /><a [href]="'tel:' + d.phone.replaceAll(' ', '')">{{ d.phone }}</a><br /><a [href]="'mailto:' + d.email">{{ d.email }}</a></div>
        }
      </div>
    </footer>

    <app-chat-widget />
  `,
})
export class App {
  protected readonly dealer = toSignal(inject(ApiService).dealer$.pipe(catchError(() => of(undefined))));
}
