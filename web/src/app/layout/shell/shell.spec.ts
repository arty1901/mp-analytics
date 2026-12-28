import { Component } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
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

  it('renders navigation, username and returns BackButton to the previous screen', async () => {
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
      Array.from(element.querySelectorAll('.shell-nav-mobile a')).map((a) => a.textContent?.trim()),
    ).toEqual(['Сводка', 'Дашборды', 'Отчёты', 'Настройки', 'ИИ']);
    expect(
      Array.from(element.querySelectorAll('.shell-nav-desktop a')).map((a) =>
        a.textContent?.trim(),
      ),
    ).toEqual(['Сводка', 'Дашборды', 'Отчёты', 'Настройки', 'ИИ']);
    expect(backButton.hide).toHaveBeenCalled();

    await router.navigateByUrl('/dashboards');
    fixture.detectChanges();
    expect(backButton.hide).toHaveBeenCalledTimes(2);

    await router.navigateByUrl('/ai');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/dashboards');
    expect(backButton.hide).toHaveBeenCalledTimes(3);

    await router.navigateByUrl('/stocks');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(2);
    const navLinks = Array.from(element.querySelectorAll<HTMLAnchorElement>('.shell-nav-mobile a'));
    expect(navLinks[1]?.classList.contains('active')).toBe(true);
    const desktopNavLinks = Array.from(
      element.querySelectorAll<HTMLAnchorElement>('.shell-nav-desktop a'),
    );
    expect(desktopNavLinks[1]?.classList.contains('active')).toBe(true);
    expect(desktopNavLinks[1]?.getAttribute('aria-current')).toBe('page');
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/dashboards');

    await router.navigateByUrl('/dashboards/funnel');
    fixture.detectChanges();
    expect(backButton.show).toHaveBeenCalledTimes(3);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/dashboards');

    fixture.destroy();
  });

  it('keeps desktop navigation before main and mobile navigation after it', async () => {
    installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/summary');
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
    await router.navigateByUrl('/summary');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    await router.navigateByUrl('/settings');
    fixture.detectChanges();
    await router.navigateByUrl('/costs');
    fixture.detectChanges();
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/settings');

    await pressBack(backButton, fixture);
    expect(router.url).toBe('/summary');

    fixture.destroy();
  });

  it('falls back to the section root when opened from a deep link', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/stocks');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/dashboards');

    fixture.destroy();
  });

  it('returns from a deep-linked AI screen to the summary', async () => {
    const backButton = installTelegram();
    configure();
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/ai');
    const fixture = TestBed.createComponent(Shell);
    fixture.detectChanges();

    expect(backButton.show).toHaveBeenCalledTimes(1);
    await pressBack(backButton, fixture);
    expect(router.url).toBe('/summary');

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
