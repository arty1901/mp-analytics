import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { TokenStore } from '../../core/auth/token-store';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import { PAGE_RELOAD } from '../../core/workspace/page-reload';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
import { periodForPreset } from '../../shared/format/period';
import { Shell } from './shell';

@Component({ template: '' })
class StubPage {}

function installTelegram(startParam?: string) {
  const backButton = {
    show: vi.fn(),
    hide: vi.fn(),
    onClick: vi.fn(),
    offClick: vi.fn(),
  };
  window.Telegram = {
    WebApp: {
      initData: 'auth_date=1&hash=test',
      ready: vi.fn(),
      expand: vi.fn(),
      onEvent: vi.fn(),
      initDataUnsafe: startParam ? { start_param: startParam } : undefined,
      BackButton: backButton,
    },
  };
  return backButton;
}

describe('Shell', () => {
  let http: HttpTestingController | null = null;

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    delete window.Telegram;
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['density'];
    document.documentElement.style.removeProperty('color-scheme');
    if (http) {
      http.verify();
      http = null;
    }
  });

  function configure(extraProviders: unknown[] = []): void {
    TestBed.configureTestingModule({
      imports: [Shell],
      providers: [
        ...(extraProviders as never[]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'overview', component: StubPage },
          { path: 'summary', component: StubPage },
          { path: 'analytics', component: StubPage },
          { path: 'analytics/assortment', component: StubPage },
          { path: 'analytics/stocks', component: StubPage },
          { path: 'analytics/ads', component: StubPage },
          { path: 'analytics/funnel', component: StubPage },
          { path: 'analytics/reviews', component: StubPage },
          { path: 'analytics/search', component: StubPage },
          { path: 'analytics/finance', component: StubPage },
          { path: 'analytics/supplies', component: StubPage },
          { path: 'analytics/prices', component: StubPage },
          { path: 'stocks', component: StubPage },
          { path: 'dashboards', component: StubPage },
          { path: 'explorer', component: StubPage },
          { path: 'reports', component: StubPage },
          { path: 'views', component: StubPage },
          { path: 'costs', component: StubPage },
          { path: 'ai', component: StubPage },
          { path: 'settings', component: StubPage },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
  }

  async function pressBack(
    backButton: ReturnType<typeof installTelegram>,
    fixture: ComponentFixture<Shell>,
  ): Promise<void> {
    const listener = backButton.onClick.mock.calls.at(-1)?.[0] as (() => void) | undefined;
    expect(listener).toBeTypeOf('function');
    listener?.();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
  }

  it('renders grouped navigation, topbar controls and mobile navigation', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.shell-brand')?.textContent).toContain('MP Analytics');
    expect(element.querySelector('.shell-user')?.textContent).toContain('dev');
    expect(
      Array.from(element.querySelectorAll('.nav-section-label')).map((label) =>
        label.textContent?.trim(),
      ),
    ).toEqual(['Мониторинг', 'Анализ', 'Данные', 'Сервис']);

    const desktopNav = element.querySelector('.shell-nav-desktop')!;
    expect(desktopNav.textContent).toContain('Обзор');
    expect(desktopNav.textContent).toContain('Аналитика');
    expect(desktopNav.textContent).toContain('Таблицы данных');
    expect(desktopNav.textContent).toContain('Отчёты');
    expect(desktopNav.textContent).toContain('Себестоимость');
    expect(desktopNav.textContent).toContain('Сохранённые представления');
    expect(desktopNav.textContent).toContain('ИИ-ассистент');
    expect(desktopNav.textContent).toContain('Настройки');
    expect(desktopNav.querySelectorAll('.nav-sublinks a')).toHaveLength(9);

    const mobileLinks = Array.from(
      element.querySelectorAll<HTMLElement>('.shell-nav-mobile a, .shell-nav-mobile button'),
    ).map((item) => item.textContent?.trim());
    expect(mobileLinks).toEqual(['Обзор', 'Аналитика', 'Таблицы', 'Отчёты', 'Ещё']);
    expect(element.querySelector('.topbar-search')).not.toBeNull();
    expect(element.querySelector('.workspace-button')).not.toBeNull();
    expect(element.querySelector('.notifications-button')).not.toBeNull();
    expect(element.querySelector('.profile-button')).not.toBeNull();
    expect(element.querySelector('.breadcrumbs')?.textContent).toContain('Обзор');
    expect(backButton.hide).toHaveBeenCalled();
    fixture.destroy();
  });

  it('highlights the active section and returns BackButton to the previous screen', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    await router.navigateByUrl('/ai');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/overview');

    await router.navigateByUrl('/analytics/stocks');
    fixture.detectChanges();
    const desktopLinks = Array.from(
      element.querySelectorAll<HTMLAnchorElement>('.shell-nav-desktop a'),
    );
    const analyticsLink = desktopLinks.find((link) => link.textContent?.trim() === 'Аналитика');
    const stocksLink = desktopLinks.find((link) => link.textContent?.trim() === 'Стоки и OOS');
    expect(analyticsLink?.classList.contains('active')).toBe(true);
    expect(stocksLink?.classList.contains('active')).toBe(true);
    expect(stocksLink?.getAttribute('aria-current')).toBe('page');
    const mobileAnalysis = Array.from(
      element.querySelectorAll<HTMLAnchorElement>('.shell-nav-mobile a'),
    ).find((link) => link.textContent?.trim() === 'Аналитика');
    expect(mobileAnalysis?.classList.contains('active')).toBe(true);

    const crumbs = Array.from(element.querySelectorAll('.breadcrumbs a, .breadcrumbs span'));
    expect(crumbs.map((item) => item.textContent?.trim())).toEqual(['Аналитика', 'Стоки и OOS']);
    expect(crumbs[0]?.getAttribute('href')).toBe('/analytics');
    expect(crumbs[1]?.getAttribute('aria-current')).toBe('page');

    await pressBack(backButton, fixture);
    expect(router.url).toBe('/overview');
    fixture.destroy();
  });

  it('keeps desktop navigation before main and mobile navigation after it', async () => {
    installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const shell = (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>('.shell')!;
    const children = Array.from(shell.children);
    const desktopIndex = children.findIndex((child) =>
      child.classList.contains('shell-nav-desktop'),
    );
    const mainIndex = children.findIndex((child) => child.tagName === 'MAIN');
    const mobileIndex = children.findIndex((child) => child.classList.contains('shell-nav-mobile'));

    expect(desktopIndex).toBeGreaterThanOrEqual(0);
    expect(desktopIndex).toBeLessThan(mainIndex);
    expect(mobileIndex).toBeGreaterThan(mainIndex);
    fixture.destroy();
  });

  it('hides the Telegram BackButton when the shell is destroyed', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/settings');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    expect(backButton.show).toHaveBeenCalledTimes(1);
    fixture.destroy();
    expect(backButton.hide).toHaveBeenCalled();
  });

  it('returns from a costs screen to the screen that opened it', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    await router.navigateByUrl('/settings');
    fixture.detectChanges();
    await router.navigateByUrl('/costs');
    fixture.detectChanges();
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/settings');

    await pressBack(backButton, fixture);
    expect(router.url).toBe('/overview');
    fixture.destroy();
  });

  it('falls back to the analytics root when opened from a dashboard deep link', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/analytics/stocks');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/analytics');
    fixture.destroy();
  });

  it('returns from a deep-linked AI screen to the overview', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/ai');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/overview');
    fixture.destroy();
  });

  it.each([
    ['summary', '/overview'],
    ['dashboards', '/analytics'],
    ['analytics', '/analytics'],
    ['assortment', '/analytics/assortment'],
    ['stocks', '/analytics/stocks'],
    ['ads', '/analytics/ads'],
    ['funnel', '/analytics/funnel'],
    ['reviews', '/analytics/reviews'],
    ['search', '/analytics/search'],
    ['finance', '/analytics/finance'],
    ['supplies', '/analytics/supplies'],
    ['prices', '/analytics/prices'],
    ['explorer', '/explorer'],
    ['reports', '/reports'],
    ['views', '/views'],
    ['costs', '/costs'],
    ['ai', '/ai'],
    ['settings', '/settings'],
  ])('opens the screen from Telegram start_param %s', async (screen, expectedUrl) => {
    installTelegram(screen);
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');

    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(router.url).toBe(expectedUrl);
    fixture.destroy();
  });

  it('ignores unknown start_param values', async () => {
    installTelegram('unknown-screen');
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');

    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(router.url).toBe('/overview');
    fixture.destroy();
  });

  it('collapses the sidebar, persists the preference and shows favorites', async () => {
    installTelegram();
    configure();
    const preferences = TestBed.inject(PreferencesService);
    const savedViews = TestBed.inject(SavedViewsService);
    savedViews.create({
      name: 'Утренний обзор',
      section: 'overview',
      route: '/overview',
      queryParams: { from: '2020-01-01', to: '2020-01-07', marketplace: 'wb' },
      periodMode: 'relative',
      favorites: true,
    });
    savedViews.create({
      name: 'Без избранного',
      section: 'explorer',
      route: '/explorer',
      queryParams: {},
      periodMode: 'fixed',
      favorites: false,
    });
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const favorites = Array.from(element.querySelectorAll('.nav-favorites a')).map((link) =>
      link.textContent?.trim(),
    );
    expect(favorites).toEqual(['Утренний обзор']);
    const favoriteLink = element.querySelector<HTMLAnchorElement>('.nav-favorites a')!;
    const favoriteUrl = new URL(favoriteLink.href, 'http://localhost');
    const expectedPeriod = periodForPreset(7);
    expect(favoriteUrl.searchParams.get('from')).toBe(expectedPeriod.from);
    expect(favoriteUrl.searchParams.get('to')).toBe(expectedPeriod.to);
    expect(favoriteUrl.searchParams.get('marketplace')).toBe('wb');

    const toggle = element.querySelector<HTMLButtonElement>('.sidebar-toggle')!;
    toggle.click();
    fixture.detectChanges();
    expect(preferences.sidebarCollapsed()).toBe(true);
    expect(element.querySelector('.shell')?.classList.contains('sidebar-collapsed')).toBe(true);
    toggle.click();
    fixture.detectChanges();
    expect(preferences.sidebarCollapsed()).toBe(false);
    fixture.destroy();
  });

  it('opens the command palette from the topbar and from Ctrl+K', async () => {
    installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('.topbar-search')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('app-command-palette [role="dialog"]')).not.toBeNull();
    http!.expectOne('/api/v1/metrics').flush([]);

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('app-command-palette [role="dialog"]')).toBeNull();

    document.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('app-command-palette [role="dialog"]')).not.toBeNull();
    http!.expectOne('/api/v1/metrics').flush([]);
    fixture.destroy();
  });

  it('opens notifications, workspace, profile and the mobile More sheet', async () => {
    installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('.notifications-button')!.click();
    fixture.detectChanges();
    expect(element.querySelector('app-notifications-panel')).not.toBeNull();
    http!
      .expectOne(
        (request) => request.url === '/api/v1/alerts/events' && request.params.get('limit') === '8',
      )
      .flush([]);
    fixture.detectChanges();
    expect(element.querySelector('app-notifications-panel')?.textContent).toContain(
      'Уведомлений пока нет',
    );
    element.querySelector<HTMLButtonElement>('.notifications-button')!.click();
    fixture.detectChanges();

    element.querySelector<HTMLButtonElement>('.workspace-button')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.workspace-menu')?.textContent).toContain('Рабочее пространство');
    expect(
      element.querySelector<HTMLAnchorElement>('.workspace-menu a')?.getAttribute('href'),
    ).toBe('/settings?section=workspace');

    element.querySelector<HTMLButtonElement>('.profile-button')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.profile-menu')?.textContent).toContain('dev');

    element.querySelector<HTMLButtonElement>('.mobile-more-button')!.click();
    fixture.detectChanges();
    const sheet = element.querySelector<HTMLElement>('.mobile-more-layer [role="dialog"]')!;
    expect(element.querySelectorAll('.mobile-more-layer .cdk-focus-trap-anchor')).toHaveLength(2);
    expect(sheet.querySelector('#mobile-more-title')?.textContent).toContain('Ещё');
    expect(sheet.textContent).toContain('Сохранённые представления');
    expect(sheet.textContent).toContain('Себестоимость');
    expect(sheet.textContent).toContain('ИИ-ассистент');
    expect(sheet.textContent).toContain('Настройки');
    sheet.querySelector<HTMLButtonElement>('.mobile-more-close')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.mobile-more-layer')).toBeNull();
    fixture.destroy();
  });

  it('lists workspaces with roles and switches the active workspace', async () => {
    installTelegram();
    const reloadSpy = vi.fn();
    configure([{ provide: PAGE_RELOAD, useValue: reloadSpy }]);
    const workspace = TestBed.inject(WorkspaceStore);
    workspace.set(
      [
        { workspaceId: 'ws-1', name: 'Основное', role: 'owner' },
        { workspaceId: 'ws-2', name: 'Магазин', role: 'editor' },
      ],
      'ws-1',
    );
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.workspace-button')?.textContent).toContain('Основное');
    element.querySelector<HTMLButtonElement>('.workspace-button')!.click();
    fixture.detectChanges();

    const options = Array.from(element.querySelectorAll<HTMLButtonElement>('.workspace-option'));
    expect(options.map((option) => option.textContent?.trim())).toEqual([
      'ОсновноеВладелец',
      'МагазинРедактор',
    ]);
    expect(options[0]?.getAttribute('aria-checked')).toBe('true');
    expect(element.querySelector('#shell-workspace-name')).not.toBeNull();

    options[1]!.click();
    fixture.detectChanges();

    expect(workspace.currentWorkspaceId()).toBe('ws-2');
    expect(element.querySelector('.workspace-button')?.textContent).toContain('Магазин');
    expect(reloadSpy).toHaveBeenCalledTimes(1);
    fixture.destroy();
  });

  it('scrolls to top when navigating to another path but not on query-only changes', async () => {
    installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/overview');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const scrollSpy = vi.mocked(window.scrollTo);
    scrollSpy.mockClear();

    await router.navigateByUrl('/analytics');
    fixture.detectChanges();
    expect(scrollSpy).toHaveBeenCalledWith(0, 0);

    scrollSpy.mockClear();
    await router.navigateByUrl('/analytics?groupBy=category');
    fixture.detectChanges();
    expect(scrollSpy).not.toHaveBeenCalled();

    fixture.destroy();
  });
});
