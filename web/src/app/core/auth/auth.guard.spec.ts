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
import { TelegramService } from '../telegram/telegram.service';
import { TokenStore } from './token-store';
import { authGuard } from './auth.guard';

@Component({ template: '' })
class DummyPage {}

describe('authGuard', () => {
  let http: HttpTestingController;
  let tokens: TokenStore;
  let router: Router;

  beforeEach(() => {
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
      },
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'error', component: DummyPage },
          { path: 'summary', component: DummyPage },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStore);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    delete window.Telegram;
    http.verify();
  });

  async function runGuard(): Promise<GuardResult> {
    const result = TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );
    return isObservable(result) ? await firstValueFrom(result) : result;
  }

  it('allows access when a valid session already exists', async () => {
    tokens.setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });

    await expect(runGuard()).resolves.toBe(true);
    http.expectNone('/api/v1/auth/telegram');
  });

  it('signs in through Telegram initData and allows access', async () => {
    const resultPromise = runGuard();

    http.expectOne('/api/v1/auth/telegram').flush({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });

    await expect(resultPromise).resolves.toBe(true);
  });

  it('does not activate routes outside Telegram', async () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: TelegramService, useValue: { isMiniApp: () => false, initData: '' } },
      ],
    });
    const isolatedHttp = TestBed.inject(HttpTestingController);

    await expect(runGuard()).resolves.toBe(false);
    isolatedHttp.expectNone('/api/v1/auth/telegram');
    isolatedHttp.verify();
  });

  it('redirects to /error when sign-in is rejected', async () => {
    const resultPromise = runGuard();

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    const result = await resultPromise;
    expect(typeof result).not.toBe('boolean');
    expect(router.serializeUrl(result as never)).toBe('/error');
  });
});
