import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { DEV_AUTH_ENABLED } from './core/auth/dev-auth';

describe('App', () => {
  afterEach(() => {
    delete window.Telegram;
  });

  it('shows the outside-Telegram stub when initData is absent', async () => {
    delete window.Telegram;
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), { provide: DEV_AUTH_ENABLED, useValue: false }],
    }).compileComponents();

    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Откройте приложение через Telegram');
    expect(element.querySelector('router-outlet')).toBeNull();
  });

  it('renders the router outlet outside Telegram in development mode', async () => {
    delete window.Telegram;
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([])],
    }).compileComponents();

    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('router-outlet')).not.toBeNull();
    expect(element.textContent).not.toContain('Откройте приложение через Telegram');
  });

  it('renders the router outlet when launched inside Telegram', async () => {
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: () => undefined,
        expand: () => undefined,
      },
    };
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([])],
    }).compileComponents();

    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('router-outlet')).not.toBeNull();
    expect(element.textContent).not.toContain('Откройте приложение через Telegram');
  });
});
