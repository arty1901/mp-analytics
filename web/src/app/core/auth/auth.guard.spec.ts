import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  GuardResult,
  Router,
  RouterStateSnapshot,
  provideRouter,
} from '@angular/router';
import { firstValueFrom, isObservable } from 'rxjs';
import { vi } from 'vitest';
import { TokenStore } from './token-store';
import { authGuard } from './auth.guard';
import { DEV_AUTH_ENABLED } from './dev-auth';

const TELEGRAM_INIT_DATA = 'auth_date=1&hash=test';

@Component({ template: '' })
class DummyPage {}

describe('authGuard', () => {
  let http: HttpTestingController | null = null;

  function configure(options: { initData?: string; devAuth?: boolean }) {
    if (options.initData) {
      window.Telegram = {
        WebApp: {
          initData: options.initData,
          ready: vi.fn(),
          expand: vi.fn(),
        },
      };
    } else {
      delete window.Telegram;
    }
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'error', component: DummyPage },
          { path: 'summary', component: DummyPage },
        ]),
        ...(options.devAuth === undefined
          ? []
          : [{ provide: DEV_AUTH_ENABLED, useValue: options.devAuth }]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    return {
      http,
      tokens: TestBed.inject(TokenStore),
      router: TestBed.inject(Router),
    };
  }

  afterEach(() => {
    delete window.Telegram;
    http?.verify();
    http = null;
  });

  async function runGuard(): Promise<GuardResult> {
    const result = TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );
    return isObservable(result) ? await firstValueFrom(result) : result;
  }

  function flushMe(http: HttpTestingController): void {
    http.expectOne('/api/v1/me').flush({
      id: 'u1',
      username: 'dev',
      telegramUserId: 42,
      workspaces: [{ workspaceId: 'ws-1', name: 'Основное', role: 'owner' }],
    });
  }

  it('allows access when a valid session already exists', async () => {
    const { http, tokens } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    tokens.setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });

    const resultPromise = runGuard();
    flushMe(http);
    await expect(resultPromise).resolves.toBe(true);
    http.expectNone('/api/v1/auth/telegram');
  });

  it('signs in through Telegram initData and allows access', async () => {
    const { http } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    const resultPromise = runGuard();

    http.expectOne('/api/v1/auth/telegram').flush({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
    flushMe(http);

    await expect(resultPromise).resolves.toBe(true);
  });

  it('does not activate routes outside Telegram', async () => {
    const { http } = configure({ devAuth: false });

    await expect(runGuard()).resolves.toBe(false);
    http.expectNone('/api/v1/auth/telegram');
    http.expectNone('/api/v1/auth/dev');
  });

  it('allows access outside Telegram in development through dev auth', async () => {
    const { http } = configure({});
    const resultPromise = runGuard();

    http.expectOne('/api/v1/auth/dev').flush({
      accessToken: 'dev-token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: null },
    });
    flushMe(http);

    await expect(resultPromise).resolves.toBe(true);
  });

  it('redirects to /error when sign-in is rejected', async () => {
    const { http, router } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    const resultPromise = runGuard();

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    const result = await resultPromise;
    expect(typeof result).not.toBe('boolean');
    expect(router.serializeUrl(result as never)).toBe('/error');
  });
});
