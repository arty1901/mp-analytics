import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import type { AuthTokenResponse } from '../api/api.models';
import { AuthService } from './auth.service';
import { DEV_AUTH_ENABLED } from './dev-auth';
import { TokenStore } from './token-store';

const TELEGRAM_INIT_DATA = 'auth_date=1&hash=test';

function tokenResponse(accessToken: string): AuthTokenResponse {
  return {
    accessToken,
    expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
    user: { id: 'u1', username: 'dev', telegramUserId: 42 },
  };
}

describe('AuthService', () => {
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
        ...(options.devAuth === undefined
          ? []
          : [{ provide: DEV_AUTH_ENABLED, useValue: options.devAuth }]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    return {
      auth: TestBed.inject(AuthService),
      http,
      tokens: TestBed.inject(TokenStore),
    };
  }

  afterEach(() => {
    delete window.Telegram;
    http?.verify();
    http = null;
  });

  it('signs in by posting initData and stores the session', () => {
    const { auth, http, tokens } = configure({
      initData: TELEGRAM_INIT_DATA,
      devAuth: false,
    });
    let response: AuthTokenResponse | undefined;
    auth.signIn().subscribe((value) => (response = value));

    const request = http.expectOne('/api/v1/auth/telegram');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ initData: TELEGRAM_INIT_DATA });
    const payload = tokenResponse('jwt-token');
    request.flush(payload);

    expect(response).toEqual(payload);
    expect(tokens.token()).toBe('jwt-token');
    expect(tokens.user()?.username).toBe('dev');
  });

  it('shares one in-flight sign-in between concurrent callers', () => {
    const { auth, http } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    const results: AuthTokenResponse[] = [];
    auth.signIn().subscribe((value) => results.push(value));
    auth.signIn().subscribe((value) => results.push(value));

    const requests = http.match('/api/v1/auth/telegram');
    expect(requests.length).toBe(1);
    requests[0].flush(tokenResponse('shared-token'));

    expect(results).toHaveLength(2);
    expect(results[0].accessToken).toBe('shared-token');
  });

  it('clears the session and propagates errors when sign-in fails', () => {
    const { auth, http, tokens } = configure({
      initData: TELEGRAM_INIT_DATA,
      devAuth: false,
    });
    let error: unknown;
    auth.signIn().subscribe({ error: (value) => (error = value) });

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    expect(error).toBeTruthy();
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('ensureAuthenticated returns true for a valid session without HTTP', () => {
    const { auth, http, tokens } = configure({
      initData: TELEGRAM_INIT_DATA,
      devAuth: false,
    });
    tokens.setSession(tokenResponse('existing-token'));
    let result: boolean | undefined;

    auth.ensureAuthenticated().subscribe((value) => (result = value));

    expect(result).toBe(true);
    http.expectNone('/api/v1/auth/telegram');
  });

  it('ensureAuthenticated signs in when there is no session', () => {
    const { auth, http } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    let result: boolean | undefined;
    auth.ensureAuthenticated().subscribe((value) => (result = value));

    http.expectOne('/api/v1/auth/telegram').flush(tokenResponse('fresh-token'));

    expect(result).toBe(true);
  });

  it('ensureAuthenticated returns false when sign-in is rejected', () => {
    const { auth, http } = configure({ initData: TELEGRAM_INIT_DATA, devAuth: false });
    let result: boolean | undefined;
    auth.ensureAuthenticated().subscribe((value) => (result = value));

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    expect(result).toBe(false);
  });

  it('ensureAuthenticated returns false outside Telegram without HTTP', () => {
    const { auth, http } = configure({ devAuth: false });
    let result: boolean | undefined;

    auth.ensureAuthenticated().subscribe((value) => (result = value));

    expect(result).toBe(false);
    http.expectNone('/api/v1/auth/telegram');
    http.expectNone('/api/v1/auth/dev');
  });

  it('uses the dev auth endpoint in development instead of Telegram validation', () => {
    const { auth, http, tokens } = configure({ initData: TELEGRAM_INIT_DATA });
    let response: AuthTokenResponse | undefined;
    auth.signIn().subscribe((value) => (response = value));

    const request = http.expectOne('/api/v1/auth/dev');
    expect(request.request.method).toBe('POST');
    request.flush(tokenResponse('dev-token'));

    expect(response?.accessToken).toBe('dev-token');
    expect(tokens.token()).toBe('dev-token');
    http.expectNone('/api/v1/auth/telegram');
  });

  it('ensureAuthenticated signs in outside Telegram in development mode', () => {
    const { auth, http, tokens } = configure({});
    let result: boolean | undefined;

    auth.ensureAuthenticated().subscribe((value) => (result = value));
    http.expectOne('/api/v1/auth/dev').flush(tokenResponse('dev-token'));

    expect(result).toBe(true);
    expect(tokens.token()).toBe('dev-token');
  });

  it('reauthenticate clears the old session and returns a new token', () => {
    const { auth, http, tokens } = configure({
      initData: TELEGRAM_INIT_DATA,
      devAuth: false,
    });
    tokens.setSession(tokenResponse('old-token'));
    let token: string | undefined;

    auth.reauthenticate().subscribe((value) => (token = value));

    expect(tokens.token()).toBeNull();
    http.expectOne('/api/v1/auth/telegram').flush(tokenResponse('new-token'));
    expect(token).toBe('new-token');
    expect(tokens.token()).toBe('new-token');
  });
});
