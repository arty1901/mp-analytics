import { vi } from 'vitest';
import { TelegramService } from './telegram.service';

describe('TelegramService', () => {
  afterEach(() => {
    delete window.Telegram;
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
});
