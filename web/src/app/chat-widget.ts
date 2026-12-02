import { Component, ElementRef, effect, inject, signal, viewChild } from '@angular/core';
import { ChatStore } from './chat-store';

@Component({
  selector: 'app-chat-widget',
  template: `
    @if (chat.isOpen()) {
      <section class="panel" role="dialog" aria-label="Chat with our assistant">
        <header>
          <div>
            <strong>Ask us anything</strong>
            <span>Usually replies instantly</span>
          </div>
          <button type="button" class="close" (click)="chat.close()" aria-label="Close chat">×</button>
        </header>

        <div class="log" #log aria-live="polite">
          @for (m of chat.messages(); track $index) {
            <p class="msg" [class.user]="m.role === 'user'">{{ m.content }}</p>
          }
          @if (chat.busy()) { <p class="msg typing" aria-label="Assistant is typing"><span></span><span></span><span></span></p> }
        </div>

        <form (submit)="$event.preventDefault(); sendDraft()">
          <input #box [value]="draft()" (input)="draft.set(box.value)" placeholder="Type your question…" maxlength="1000"
                 aria-label="Your message" [disabled]="chat.busy()" />
          <button type="submit" [disabled]="chat.busy() || !draft().trim()">Send</button>
        </form>
        <p class="small">AI assistant: it can make mistakes, so please confirm details with us.</p>
      </section>
    } @else {
      <button type="button" class="launcher" (click)="chat.open()">
        <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 5h16v11H8l-4 4z" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/></svg>
        Chat with us
      </button>
    }
  `,
  styles: `
    :host { position: fixed; right: 1rem; bottom: 1rem; z-index: 50; }
    .launcher { display: flex; align-items: center; gap: .5rem; padding: .85rem 1.2rem; border: 0; border-radius: 999px; background: var(--accent); color: var(--on-accent); font: inherit; font-weight: 600; cursor: pointer; box-shadow: 0 6px 20px rgb(0 0 0 / .18); }
    .launcher svg { width: 20px; }
    .panel { width: min(380px, calc(100vw - 2rem)); height: min(560px, calc(100dvh - 2rem)); display: flex; flex-direction: column; background: var(--surface); border: 1px solid var(--border); border-radius: 16px; overflow: hidden; box-shadow: 0 12px 40px rgb(0 0 0 / .22); }
    header { display: flex; justify-content: space-between; align-items: center; padding: .9rem 1rem; background: var(--accent); color: var(--on-accent); }
    header div { display: grid; }
    header span { font-size: .78rem; opacity: .85; }
    .close { background: none; border: 0; color: inherit; font-size: 1.6rem; line-height: 1; cursor: pointer; padding: 0 .25rem; }
    .log { flex: 1; overflow-y: auto; padding: 1rem; display: flex; flex-direction: column; gap: .6rem; }
    .msg { margin: 0; padding: .6rem .8rem; border-radius: 14px 14px 14px 4px; background: var(--surface-2); max-width: 85%; line-height: 1.45; white-space: pre-wrap; align-self: flex-start; }
    .msg.user { align-self: flex-end; background: var(--accent); color: var(--on-accent); border-radius: 14px 14px 4px 14px; }
    .typing { display: flex; gap: 4px; }
    .typing span { width: 7px; height: 7px; border-radius: 50%; background: var(--muted); animation: blink 1.2s infinite; }
    .typing span:nth-child(2) { animation-delay: .2s; } .typing span:nth-child(3) { animation-delay: .4s; }
    @keyframes blink { 0%, 80%, 100% { opacity: .25 } 40% { opacity: 1 } }
    @media (prefers-reduced-motion: reduce) { .typing span { animation: none; opacity: .6; } }
    form { display: flex; gap: .5rem; padding: .75rem; border-top: 1px solid var(--border); }
    input { flex: 1; min-width: 0; font: inherit; padding: .6rem .7rem; border: 1px solid var(--border); border-radius: 10px; background: var(--bg); color: var(--ink); }
    form button { padding: 0 1rem; border: 0; border-radius: 10px; background: var(--accent); color: var(--on-accent); font: inherit; font-weight: 600; cursor: pointer; }
    form button[disabled] { opacity: .5; cursor: default; }
    .small { margin: 0; padding: 0 .75rem .6rem; font-size: .72rem; color: var(--muted); }
  `,
})
export class ChatWidget {
  protected readonly chat = inject(ChatStore);
  protected readonly draft = signal('');
  private readonly log = viewChild<ElementRef<HTMLElement>>('log');

  constructor() {
    // Keep the newest message in view.
    effect(() => {
      this.chat.messages();
      this.chat.busy();
      const el = this.log()?.nativeElement;
      if (el) queueMicrotask(() => (el.scrollTop = el.scrollHeight));
    });
  }

  sendDraft(): void {
    this.chat.send(this.draft());
    this.draft.set('');
  }
}
