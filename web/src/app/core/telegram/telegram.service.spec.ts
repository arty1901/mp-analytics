import { vi } from 'vitest';
import { TelegramService } from './telegram.service';

const THEME_VARIABLES = [
  '--tg-theme-bg-color',
  '--tg-theme-text-color',
  '--tg-theme-secondary-bg-color',
];

describe('TelegramService', () => {
  afterEach(() => {
    delete window.Telegram;
    const root = document.documentElement;
    delete root.dataset['theme'];
    root.style.colorScheme = '';
    for (const variable of THEME_VARIABLES) {
      root.style.removeProperty(variable);
    }
  });

  it('is outside a Mini App when Telegram is absent', () => {
    delete window.Telegram;

    const service = new TelegramService();

    expect(service.isMiniApp()).toBe(false);
    expect(service.initData).toBe('');
  });

  it('is outside a Mini App when initData is empty', () => {
    window.Telegram = {
      WebApp: {
        initData: '',
        ready: vi.fn(),
        expand: vi.fn(),
      },
    };

    const service = new TelegramService();

    expect(service.isMiniApp()).toBe(false);
  });

  it('initializes Telegram when initData is present', () => {
    const ready = vi.fn();
    const expand = vi.fn();
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready,
        expand,
      },
    };

    const service = new TelegramService();

    expect(service.isMiniApp()).toBe(true);
    expect(service.initData).toBe('auth_date=1&hash=test');
    expect(ready).toHaveBeenCalledTimes(1);
    expect(expand).toHaveBeenCalledTimes(1);
  });

  it('applies Telegram theme params and color scheme', () => {
    const setHeaderColor = vi.fn();
    const setBackgroundColor = vi.fn();
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
        colorScheme: 'dark',
        themeParams: {
          bg_color: '#101010',
          text_color: '#f5f5f5',
          secondary_bg_color: '#202020',
        },
        setHeaderColor,
        setBackgroundColor,
      },
    };

    const service = new TelegramService();

    const root = document.documentElement;
    expect(service.colorScheme()).toBe('dark');
    expect(root.dataset['theme']).toBe('dark');
    expect(root.style.colorScheme).toBe('dark');
    expect(root.style.getPropertyValue('--tg-theme-bg-color')).toBe('#101010');
    expect(root.style.getPropertyValue('--tg-theme-text-color')).toBe('#f5f5f5');
    expect(root.style.getPropertyValue('--tg-theme-secondary-bg-color')).toBe('#202020');
    expect(setHeaderColor).toHaveBeenCalledWith('#101010');
    expect(setBackgroundColor).toHaveBeenCalledWith('#101010');
  });

  it('updates the theme when Telegram emits themeChanged', () => {
    const onEvent = vi.fn();
    const themeParams: Record<string, string> = {
      bg_color: '#101010',
      text_color: '#f5f5f5',
    };
    const webApp = {
      initData: 'auth_date=1&hash=test',
      ready: vi.fn(),
      expand: vi.fn(),
      colorScheme: 'dark' as 'light' | 'dark',
      themeParams,
      onEvent,
    };
    window.Telegram = { WebApp: webApp };
    const service = new TelegramService();

    const handler = onEvent.mock.calls[0]?.[1] as () => void;
    webApp.colorScheme = 'light';
    webApp.themeParams = { bg_color: '#ffffff', text_color: '#000000' };
    handler();

    const root = document.documentElement;
    expect(service.colorScheme()).toBe('light');
    expect(root.dataset['theme']).toBe('light');
    expect(root.style.colorScheme).toBe('light');
    expect(root.style.getPropertyValue('--tg-theme-bg-color')).toBe('#ffffff');
    expect(root.style.getPropertyValue('--tg-theme-text-color')).toBe('#000000');
  });

  it('wires Telegram BackButton visibility and handler', () => {
    const show = vi.fn();
    const hide = vi.fn();
    const onClick = vi.fn();
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
        BackButton: { show, hide, onClick, offClick: vi.fn() },
      },
    };
    const service = new TelegramService();
    const handler = vi.fn();

    service.showBackButton(handler);
    expect(show).toHaveBeenCalledTimes(1);
    const listener = onClick.mock.calls[0]?.[0] as () => void;
    listener();
    expect(handler).toHaveBeenCalledTimes(1);

    service.hideBackButton();
    expect(hide).toHaveBeenCalledTimes(1);
    listener();
    expect(handler).toHaveBeenCalledTimes(1);
  });

  it('exposes start_param from initDataUnsafe', () => {
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
        initDataUnsafe: { start_param: 'settings' },
      },
    };

    const service = new TelegramService();

    expect(service.startParam()).toBe('settings');
  });
});
