import { Injectable, signal } from '@angular/core';
import type { TelegramColorScheme, TelegramWebApp } from './telegram-web-app';

const THEME_PARAM_VARIABLES: Record<string, string> = {
  bg_color: '--tg-theme-bg-color',
  text_color: '--tg-theme-text-color',
  hint_color: '--tg-theme-hint-color',
  link_color: '--tg-theme-link-color',
  button_color: '--tg-theme-button-color',
  button_text_color: '--tg-theme-button-text-color',
  secondary_bg_color: '--tg-theme-secondary-bg-color',
  header_bg_color: '--tg-theme-header-bg-color',
  accent_text_color: '--tg-theme-accent-text-color',
  section_bg_color: '--tg-theme-section-bg-color',
  section_header_text_color: '--tg-theme-section-header-text-color',
  subtitle_text_color: '--tg-theme-subtitle-text-color',
  destructive_text_color: '--tg-theme-destructive-text-color',
  bottom_bar_bg_color: '--tg-theme-bottom-bar-bg-color',
};

@Injectable({ providedIn: 'root' })
export class TelegramService {
  private readonly webApp: TelegramWebApp | undefined = window.Telegram?.WebApp;
  private backHandler: (() => void) | null = null;
  private colorSchemeOverride: TelegramColorScheme | null = null;
  private readonly handleThemeChanged = (): void => {
    this.applyTheme();
  };

  readonly isMiniApp = signal(Boolean(this.webApp?.initData));
  readonly colorScheme = signal<TelegramColorScheme>(this.initialColorScheme());
  readonly themeParams = signal<Record<string, string>>({});
  readonly startParam = signal<string | null>(this.webApp?.initDataUnsafe?.start_param ?? null);

  constructor() {
    if (this.isMiniApp()) {
      this.webApp?.ready();
      this.webApp?.expand();
      this.webApp?.disableVerticalSwipes?.();
      this.applyTheme();
      this.webApp?.onEvent?.('themeChanged', this.handleThemeChanged);
      this.webApp?.BackButton?.onClick(() => this.backHandler?.());
    } else {
      this.watchSystemColorScheme();
    }
  }

  get initData(): string {
    return this.webApp?.initData ?? '';
  }

  showBackButton(handler: () => void): void {
    this.backHandler = handler;
    this.webApp?.BackButton?.show();
  }

  hideBackButton(): void {
    this.backHandler = null;
    this.webApp?.BackButton?.hide();
  }

  openExternalLink(url: string): boolean {
    const webApp = this.webApp;
    if (!this.isMiniApp() || typeof webApp?.openLink !== 'function') {
      return false;
    }

    webApp.openLink(url);
    return true;
  }

  setColorSchemeOverride(scheme: TelegramColorScheme | null): void {
    this.colorSchemeOverride = scheme;
    const root = document.documentElement;
    if (scheme) {
      this.colorScheme.set(scheme);
      root.dataset['theme'] = scheme;
      root.style.colorScheme = scheme;
      return;
    }

    const base = this.initialColorScheme();
    this.colorScheme.set(base);
    if (this.isMiniApp()) {
      root.dataset['theme'] = base;
      root.style.colorScheme = base;
    } else {
      delete root.dataset['theme'];
      root.style.removeProperty('color-scheme');
    }
  }

  private initialColorScheme(): TelegramColorScheme {
    if (this.isMiniApp()) {
      return this.webApp?.colorScheme === 'dark' ? 'dark' : 'light';
    }

    return systemPrefersDark() ? 'dark' : 'light';
  }

  private watchSystemColorScheme(): void {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return;
    }

    const media = window.matchMedia('(prefers-color-scheme: dark)');
    this.colorScheme.set(media.matches ? 'dark' : 'light');
    media.addEventListener('change', (event) => {
      if (!this.colorSchemeOverride) {
        this.colorScheme.set(event.matches ? 'dark' : 'light');
      }
    });
  }

  private applyTheme(): void {
    const webApp = this.webApp;
    if (!webApp) {
      return;
    }

    const scheme = this.colorSchemeOverride ?? this.initialColorScheme();
    this.colorScheme.set(scheme);
    const root = document.documentElement;
    root.dataset['theme'] = scheme;
    root.style.colorScheme = scheme;

    const params = webApp.themeParams ?? {};
    this.themeParams.set({ ...params });
    for (const [key, variable] of Object.entries(THEME_PARAM_VARIABLES)) {
      const value = params[key];
      if (value) {
        root.style.setProperty(variable, value);
      } else {
        root.style.removeProperty(variable);
      }
    }

    const background = params['bg_color'];
    if (background) {
      webApp.setHeaderColor?.(params['header_bg_color'] ?? background);
      webApp.setBackgroundColor?.(background);
    }
  }
}

function systemPrefersDark(): boolean {
  return (
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-color-scheme: dark)').matches
  );
}
