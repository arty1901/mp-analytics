import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import type { AuthTokenResponse } from '../api/api.models';
import { TelegramService } from '../telegram/telegram.service';
import { AuthService } from './auth.service';
import { TokenStore } from './token-store';

function tokenResponse(accessToken: string): AuthTokenResponse {
  return {
    accessToken,
    expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
    user: { id: 'u1', username: 'dev', telegramUserId: 42 },
  };
}

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;
  let tokens: TokenStore;

  beforeEach(() => {
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
      },
    };
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStore);
  });

  afterEach(() => {
    delete window.Telegram;
    http.verify();
  });

  it('signs in by posting initData and stores the session', () => {
    let response: AuthTokenResponse | undefined;
    auth.signIn().subscribe((value) => (response = value));

    const request = http.expectOne('/api/v1/auth/telegram');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ initData: 'auth_date=1&hash=test' });
    const payload = tokenResponse('jwt-token');
    request.flush(payload);

    expect(response).toEqual(payload);
    expect(tokens.token()).toBe('jwt-token');
    expect(tokens.user()?.username).toBe('dev');
  });

  it('shares one in-flight sign-in between concurrent callers', () => {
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
    let error: unknown;
    auth.signIn().subscribe({ error: (value) => (error = value) });

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    expect(error).toBeTruthy();
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('ensureAuthenticated returns true for a valid session without HTTP', () => {
    tokens.setSession(tokenResponse('existing-token'));
    let result: boolean | undefined;

    auth.ensureAuthenticated().subscribe((value) => (result = value));

    expect(result).toBe(true);
    http.expectNone('/api/v1/auth/telegram');
  });

  it('ensureAuthenticated signs in when there is no session', () => {
    let result: boolean | undefined;
    auth.ensureAuthenticated().subscribe((value) => (result = value));

    http.expectOne('/api/v1/auth/telegram').flush(tokenResponse('fresh-token'));

    expect(result).toBe(true);
  });

  it('ensureAuthenticated returns false when sign-in is rejected', () => {
    let result: boolean | undefined;
    auth.ensureAuthenticated().subscribe((value) => (result = value));

    http
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Доступ запрещён' }, { status: 403, statusText: 'Forbidden' });

    expect(result).toBe(false);
  });

  it('ensureAuthenticated returns false outside Telegram without HTTP', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: TelegramService,
          useValue: { isMiniApp: () => false, initData: '' },
        },
      ],
    });
    const isolatedAuth = TestBed.inject(AuthService);
    const isolatedHttp = TestBed.inject(HttpTestingController);
    let result: boolean | undefined;

    isolatedAuth.ensureAuthenticated().subscribe((value) => (result = value));

    expect(result).toBe(false);
    isolatedHttp.expectNone('/api/v1/auth/telegram');
    isolatedHttp.verify();
  });

  it('reauthenticate clears the old session and returns a new token', () => {
    tokens.setSession(tokenResponse('old-token'));
    let token: string | undefined;

    auth.reauthenticate().subscribe((value) => (token = value));

    expect(tokens.token()).toBeNull();
    http.expectOne('/api/v1/auth/telegram').flush(tokenResponse('new-token'));
    expect(token).toBe('new-token');
    expect(tokens.token()).toBe('new-token');
  });
});
