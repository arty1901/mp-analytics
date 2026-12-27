import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { TokenStore } from '../../core/auth/token-store';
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
  afterEach(() => {
    delete window.Telegram;
  });

  function configure(): void {
    TestBed.configureTestingModule({
      imports: [Shell],
      providers: [
        provideRouter([
          { path: 'summary', component: StubPage },
          { path: 'dashboards', component: StubPage },
          { path: 'assortment', component: StubPage },
          { path: 'stocks', component: StubPage },
          { path: 'ads', component: StubPage },
          { path: 'dashboards/funnel', component: StubPage },
          { path: 'dashboards/reviews', component: StubPage },
          { path: 'dashboards/search', component: StubPage },
          { path: 'dashboards/finance', component: StubPage },
          { path: 'dashboards/supplies', component: StubPage },
          { path: 'dashboards/prices', component: StubPage },
          { path: 'reports', component: StubPage },
          { path: 'costs', component: StubPage },
          { path: 'ai', component: StubPage },
          { path: 'settings', component: StubPage },
        ]),
      ],
    });
  }

  it('renders navigation, username and toggles BackButton by route', async () => {
    const backButton = installTelegram();
    configure();
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/summary');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.shell-brand')?.textContent).toContain('MP Analytics');
    expect(element.querySelector('.shell-user')?.textContent).toContain('dev');
    expect(
      Array.from(element.querySelectorAll('.shell-nav a')).map((a) => a.textContent?.trim()),
    ).toEqual(['Сводка', 'Дашборды', 'Отчёты', 'Настройки', 'ИИ']);
    expect(backButton.hide).toHaveBeenCalled();

    await router.navigateByUrl('/dashboards');
    fixture.detectChanges();
    expect(backButton.hide).toHaveBeenCalledTimes(2);

    await router.navigateByUrl('/ai');
    fixture.detectChanges();
    expect(backButton.hide).toHaveBeenCalledTimes(3);

    await router.navigateByUrl('/stocks');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(1);
    const navLinks = Array.from(element.querySelectorAll<HTMLAnchorElement>('.shell-nav a'));
    expect(navLinks[1]?.classList.contains('active')).toBe(true);
    const dashboardListener = backButton.onClick.mock.calls[0]?.[0] as () => void;
    dashboardListener();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    expect(router.url).toBe('/dashboards');

    await router.navigateByUrl('/reports');
    fixture.detectChanges();
    const reportsListener = backButton.onClick.mock.calls.at(-1)?.[0] as () => void;
    reportsListener();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    expect(router.url).toBe('/summary');

    await router.navigateByUrl('/dashboards/funnel');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(3);
    const funnelListener = backButton.onClick.mock.calls.at(-1)?.[0] as () => void;
    funnelListener();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    expect(router.url).toBe('/dashboards');

    fixture.destroy();
  });

  it.each([
    ['reports', '/reports'],
    ['dashboards', '/dashboards'],
    ['assortment', '/assortment'],
    ['stocks', '/stocks'],
    ['ads', '/ads'],
    ['funnel', '/dashboards/funnel'],
    ['reviews', '/dashboards/reviews'],
    ['search', '/dashboards/search'],
    ['finance', '/dashboards/finance'],
    ['supplies', '/dashboards/supplies'],
    ['prices', '/dashboards/prices'],
    ['costs', '/costs'],
    ['ai', '/ai'],
  ])('opens the screen from Telegram start_param %s', async (screen, expectedUrl) => {
    installTelegram(screen);
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/summary');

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
    await router.navigateByUrl('/summary');

    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(router.url).toBe('/summary');
    fixture.destroy();
  });
});
