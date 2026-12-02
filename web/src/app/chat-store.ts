import { Injectable, inject, signal } from '@angular/core';
import { ApiService, ChatMessage } from './api.service';

/** Holds the chat conversation so it survives page navigation. */
@Injectable({ providedIn: 'root' })
export class ChatStore {
  private readonly api = inject(ApiService);

  readonly isOpen = signal(false);
  readonly busy = signal(false);
  readonly messages = signal<ChatMessage[]>([
    { role: 'assistant', content: "Hi! I can tell you about any of our cars, or help you book a viewing. What are you looking for?" },
  ]);

  open(prefill?: string): void {
    this.isOpen.set(true);
    if (prefill) this.send(prefill);
  }

  close(): void {
    this.isOpen.set(false);
  }

  send(text: string): void {
    const content = text.trim().slice(0, 1000);
    if (!content || this.busy()) return;

    this.messages.update(m => [...m, { role: 'user', content }]);
    this.busy.set(true);

    // The greeting is display-only, so the API ignores leading assistant messages.
    this.api.chat(this.messages()).subscribe({
      next: res => {
        this.messages.update(m => [...m, { role: 'assistant', content: res.reply }]);
        this.busy.set(false);
      },
      error: err => {
        const msg = err?.status === 429
          ? err?.error?.error ?? "You've sent a lot of messages. Please give us a call."
          : "Sorry, I'm having trouble connecting. Please try again, or give us a call.";
        this.messages.update(m => [...m, { role: 'assistant', content: msg }]);
        this.busy.set(false);
      },
    });
  }
}
