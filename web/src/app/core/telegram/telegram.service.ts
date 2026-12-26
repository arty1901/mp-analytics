import { Injectable, signal } from '@angular/core';
import type { TelegramWebApp } from './telegram-web-app';

@Injectable({ providedIn: 'root' })
export class TelegramService {
  private readonly webApp: TelegramWebApp | undefined = window.Telegram?.WebApp;

  readonly isMiniApp = signal(Boolean(this.webApp?.initData));

  constructor() {
    if (this.isMiniApp()) {
      this.webApp?.ready();
      this.webApp?.expand();
    }
  }

  get initData(): string {
    return this.webApp?.initData ?? '';
  }
}
