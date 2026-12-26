export interface TelegramWebApp {
  readonly initData: string;

  ready(): void;

  expand(): void;
}

declare global {
  interface Window {
    Telegram?: {
      WebApp?: TelegramWebApp;
    };
  }
}
