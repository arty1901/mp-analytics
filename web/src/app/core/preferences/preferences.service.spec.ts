import { TestBed } from '@angular/core/testing';
import { PreferencesService, PREFERENCES_STORAGE_KEY } from './preferences.service';

describe('PreferencesService', () => {
  beforeEach(() => {
    localStorage.clear();
    resetDomTheme();
  });

  afterEach(() => {
    localStorage.clear();
    resetDomTheme();
  });

  function createService(): PreferencesService {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    return TestBed.inject(PreferencesService);
  }

  function resetDomTheme(): void {
    const root = document.documentElement;
    delete root.dataset['theme'];
    delete root.dataset['density'];
    root.style.removeProperty('color-scheme');
  }

  it('starts with accessible defaults and does not force a theme attribute', () => {
    const service = createService();

    expect(service.theme()).toBe('system');
    expect(service.density()).toBe('standard');
    expect(service.sidebarCollapsed()).toBe(false);
    expect(service.numberFormat()).toBe('ru');
    expect(service.dateFormat()).toBe('dd.MM.yyyy');
    expect(document.documentElement.dataset['theme']).toBeUndefined();
    expect(document.documentElement.dataset['density']).toBeUndefined();
  });

  it('persists updates and applies them to the document root', () => {
    const service = createService();

    service.update({
      theme: 'dark',
      density: 'compact',
      sidebarCollapsed: true,
      numberFormat: 'en',
      dateFormat: 'yyyy-MM-dd',
    });

    const root = document.documentElement;
    expect(root.dataset['theme']).toBe('dark');
    expect(root.style.colorScheme).toBe('dark');
    expect(root.dataset['density']).toBe('compact');
    expect(JSON.parse(localStorage.getItem(PREFERENCES_STORAGE_KEY) ?? '{}')).toMatchObject({
      theme: 'dark',
      density: 'compact',
      sidebarCollapsed: true,
      numberFormat: 'en',
      dateFormat: 'yyyy-MM-dd',
    });
  });

  it('restores saved preferences for a new service instance', () => {
    const first = createService();
    first.update({ theme: 'light', density: 'compact', numberFormat: 'en' });

    const second = createService();

    expect(second.theme()).toBe('light');
    expect(second.density()).toBe('compact');
    expect(second.numberFormat()).toBe('en');
    expect(second.dateFormat()).toBe('dd.MM.yyyy');
    expect(document.documentElement.dataset['theme']).toBe('light');
    expect(document.documentElement.dataset['density']).toBe('compact');
  });

  it('ignores corrupted storage and invalid values', () => {
    localStorage.setItem(PREFERENCES_STORAGE_KEY, '{not-json');
    expect(createService().theme()).toBe('system');

    localStorage.setItem(
      PREFERENCES_STORAGE_KEY,
      JSON.stringify({
        theme: 'neon',
        density: 'compact',
        sidebarCollapsed: 'yes',
        numberFormat: 'en',
        dateFormat: 'iso',
      }),
    );
    const service = createService();

    expect(service.theme()).toBe('system');
    expect(service.density()).toBe('compact');
    expect(service.sidebarCollapsed()).toBe(false);
    expect(service.numberFormat()).toBe('en');
    expect(service.dateFormat()).toBe('dd.MM.yyyy');
  });

  it('removes the explicit theme override when switching back to system', () => {
    const service = createService();
    service.update({ theme: 'dark' });
    expect(document.documentElement.dataset['theme']).toBe('dark');

    service.update({ theme: 'system' });

    expect(document.documentElement.dataset['theme']).toBeUndefined();
    expect(document.documentElement.style.colorScheme).toBe('');
    expect(service.theme()).toBe('system');
  });

  it('resets preferences and clears persisted storage', () => {
    const service = createService();
    service.update({ theme: 'dark', density: 'compact', sidebarCollapsed: true });

    service.reset();

    expect(service.theme()).toBe('system');
    expect(service.density()).toBe('standard');
    expect(service.sidebarCollapsed()).toBe(false);
    expect(service.numberFormat()).toBe('ru');
    expect(service.dateFormat()).toBe('dd.MM.yyyy');
    expect(localStorage.getItem(PREFERENCES_STORAGE_KEY)).toBeNull();
    expect(document.documentElement.dataset['theme']).toBeUndefined();
    expect(document.documentElement.dataset['density']).toBeUndefined();
  });
});
