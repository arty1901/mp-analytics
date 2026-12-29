import { Injectable, inject, signal } from '@angular/core';
import { TelegramService } from '../telegram/telegram.service';

export type ThemePreference = 'system' | 'light' | 'dark';
export type DensityPreference = 'standard' | 'compact';
export type NumberFormatPreference = 'ru' | 'en';
export type DateFormatPreference = 'dd.MM.yyyy' | 'yyyy-MM-dd';

export interface UserPreferences {
  theme: ThemePreference;
  density: DensityPreference;
  sidebarCollapsed: boolean;
  numberFormat: NumberFormatPreference;
  dateFormat: DateFormatPreference;
}

export const PREFERENCES_STORAGE_KEY = 'mp-analytics.preferences.v1';

export function preferencesStorageKey(workspaceId: string | null = null): string {
  return workspaceId ? `${PREFERENCES_STORAGE_KEY}.${workspaceId}` : PREFERENCES_STORAGE_KEY;
}

export const DEFAULT_PREFERENCES: UserPreferences = {
  theme: 'system',
  density: 'standard',
  sidebarCollapsed: false,
  numberFormat: 'ru',
  dateFormat: 'dd.MM.yyyy',
};

@Injectable({ providedIn: 'root' })
export class PreferencesService {
  private readonly telegram = inject(TelegramService, { optional: true });

  readonly theme = signal<ThemePreference>(DEFAULT_PREFERENCES.theme);
  readonly density = signal<DensityPreference>(DEFAULT_PREFERENCES.density);
  readonly sidebarCollapsed = signal(DEFAULT_PREFERENCES.sidebarCollapsed);
  readonly numberFormat = signal<NumberFormatPreference>(DEFAULT_PREFERENCES.numberFormat);
  readonly dateFormat = signal<DateFormatPreference>(DEFAULT_PREFERENCES.dateFormat);
  private workspaceId: string | null = null;

  constructor() {
    this.applySettings(loadPreferences(preferencesStorageKey()));
  }

  useWorkspace(workspaceId: string | null): void {
    this.workspaceId = workspaceId;
    this.applySettings(loadPreferences(preferencesStorageKey(workspaceId)));
  }

  update(patch: Partial<UserPreferences>): void {
    if (patch.theme !== undefined) {
      this.theme.set(patch.theme);
    }
    if (patch.density !== undefined) {
      this.density.set(patch.density);
    }
    if (patch.sidebarCollapsed !== undefined) {
      this.sidebarCollapsed.set(patch.sidebarCollapsed);
    }
    if (patch.numberFormat !== undefined) {
      this.numberFormat.set(patch.numberFormat);
    }
    if (patch.dateFormat !== undefined) {
      this.dateFormat.set(patch.dateFormat);
    }

    this.persist();
    this.applyDom();
  }

  reset(): void {
    this.theme.set(DEFAULT_PREFERENCES.theme);
    this.density.set(DEFAULT_PREFERENCES.density);
    this.sidebarCollapsed.set(DEFAULT_PREFERENCES.sidebarCollapsed);
    this.numberFormat.set(DEFAULT_PREFERENCES.numberFormat);
    this.dateFormat.set(DEFAULT_PREFERENCES.dateFormat);
    try {
      localStorage.removeItem(preferencesStorageKey(this.workspaceId));
    } catch {
      // Storage may be unavailable in private mode; defaults still apply.
    }
    this.applyDom();
  }

  private applySettings(preferences: UserPreferences): void {
    this.theme.set(preferences.theme);
    this.density.set(preferences.density);
    this.sidebarCollapsed.set(preferences.sidebarCollapsed);
    this.numberFormat.set(preferences.numberFormat);
    this.dateFormat.set(preferences.dateFormat);
    this.applyDom();
  }

  private persist(): void {
    try {
      localStorage.setItem(
        preferencesStorageKey(this.workspaceId),
        JSON.stringify({
          theme: this.theme(),
          density: this.density(),
          sidebarCollapsed: this.sidebarCollapsed(),
          numberFormat: this.numberFormat(),
          dateFormat: this.dateFormat(),
        }),
      );
    } catch {
      // Storage may be unavailable or full; in-memory preferences remain active.
    }
  }

  private applyDom(): void {
    if (typeof document === 'undefined') {
      return;
    }

    const root = document.documentElement;
    const theme = this.theme();
    if (this.telegram && typeof this.telegram.setColorSchemeOverride === 'function') {
      this.telegram.setColorSchemeOverride(theme === 'system' ? null : theme);
    } else if (theme === 'system') {
      delete root.dataset['theme'];
      root.style.removeProperty('color-scheme');
    } else {
      root.dataset['theme'] = theme;
      root.style.colorScheme = theme;
    }

    if (this.density() === 'compact') {
      root.dataset['density'] = 'compact';
    } else {
      delete root.dataset['density'];
    }
  }
}

function loadPreferences(storageKey: string): UserPreferences {
  try {
    const raw = localStorage.getItem(storageKey);
    if (!raw) {
      return DEFAULT_PREFERENCES;
    }

    const parsed: unknown = JSON.parse(raw);
    if (!parsed || typeof parsed !== 'object') {
      return DEFAULT_PREFERENCES;
    }

    const data = parsed as Record<string, unknown>;
    return {
      theme: isTheme(data['theme']) ? data['theme'] : DEFAULT_PREFERENCES.theme,
      density: isDensity(data['density']) ? data['density'] : DEFAULT_PREFERENCES.density,
      sidebarCollapsed:
        typeof data['sidebarCollapsed'] === 'boolean'
          ? data['sidebarCollapsed']
          : DEFAULT_PREFERENCES.sidebarCollapsed,
      numberFormat: isNumberFormat(data['numberFormat'])
        ? data['numberFormat']
        : DEFAULT_PREFERENCES.numberFormat,
      dateFormat: isDateFormat(data['dateFormat'])
        ? data['dateFormat']
        : DEFAULT_PREFERENCES.dateFormat,
    };
  } catch {
    return DEFAULT_PREFERENCES;
  }
}

function isTheme(value: unknown): value is ThemePreference {
  return value === 'system' || value === 'light' || value === 'dark';
}

function isDensity(value: unknown): value is DensityPreference {
  return value === 'standard' || value === 'compact';
}

function isNumberFormat(value: unknown): value is NumberFormatPreference {
  return value === 'ru' || value === 'en';
}

function isDateFormat(value: unknown): value is DateFormatPreference {
  return value === 'dd.MM.yyyy' || value === 'yyyy-MM-dd';
}
