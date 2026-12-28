export type TelegramColorScheme = 'light' | 'dark';

export interface TelegramBackButton {
  show(): void;
  hide(): void;
  onClick(callback: () => void): void;
  offClick(callback: () => void): void;
}

export interface TelegramWebApp {
  readonly initData: string;
  readonly colorScheme?: TelegramColorScheme;
  readonly themeParams?: Record<string, string>;
  readonly initDataUnsafe?: { readonly start_param?: string };
  readonly BackButton?: TelegramBackButton;

  ready(): void;
  expand(): void;
  setHeaderColor?(color: string): void;
  setBackgroundColor?(color: string): void;
  openLink?(url: string): void;
  disableVerticalSwipes?(): void;
  onEvent?(event: string, handler: () => void): void;
  offEvent?(event: string, handler: () => void): void;
}

declare global {
  interface Window {
    Telegram?: {
      WebApp?: TelegramWebApp;
    };
  }
}
