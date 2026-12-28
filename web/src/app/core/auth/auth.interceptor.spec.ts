import {
  HttpClient,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { authInterceptor } from './auth.interceptor';
import { TokenStore } from './token-store';

describe('authInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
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
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStore);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    delete window.Telegram;
    httpMock.verify();
  });

  function setSession(token: string): void {
    tokens.setSession({
      accessToken: token,
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
  }

  function authPayload(accessToken: string) {
    return {
      accessToken,
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    };
  }

  it('attaches the bearer token to API requests', () => {
    setSession('old-token');

    http.get('/api/v1/dashboard/summary').subscribe();

    const request = httpMock.expectOne('/api/v1/dashboard/summary');
    expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
    request.flush({});
  });

  it('does not attach a token to auth endpoints', () => {
    setSession('old-token');

    http.post('/api/v1/auth/telegram', { initData: 'x' }).subscribe();

    const request = httpMock.expectOne('/api/v1/auth/telegram');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(authPayload('new-token'));
  });

  it('attaches the token to same-origin absolute API URLs only', () => {
    setSession('old-token');
    const apiUrl = `${window.location.origin}/api/v1/dashboard/summary`;

    http.get(apiUrl).subscribe();

    const request = httpMock.expectOne(apiUrl);
    expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
    request.flush({});
  });

  it('does not attach the token or reauthenticate for external or non-API URLs', () => {
    setSession('old-token');

    http.get('https://storage.example.test/reports/file.xlsx').subscribe();
    http.get('//evil.example.test/api/v1/reports').subscribe();
    http.get('/assets/config.json').subscribe();

    for (const url of [
      'https://storage.example.test/reports/file.xlsx',
      '//evil.example.test/api/v1/reports',
      '/assets/config.json',
    ]) {
      const request = httpMock.expectOne(url);
      expect(request.request.headers.has('Authorization')).toBe(false);
      request.flush({});
    }

    httpMock.expectNone('/api/v1/auth/telegram');
  });

  it('shares one reauthentication request between parallel 401 responses', () => {
    setSession('old-token');
    const results: unknown[] = [];

    http.get('/api/v1/reports').subscribe((value) => results.push(value));
    http.get('/api/v1/costs').subscribe((value) => results.push(value));

    httpMock
      .expectOne('/api/v1/reports')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    httpMock
      .expectOne('/api/v1/costs')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });

    const authRequests = httpMock.match('/api/v1/auth/telegram');
    expect(authRequests).toHaveLength(1);
    authRequests[0]!.flush(authPayload('new-token'));

    const retries = httpMock.match(
      (request) => request.url === '/api/v1/reports' || request.url === '/api/v1/costs',
    );
    expect(retries).toHaveLength(2);
    for (const retry of retries) {
      expect(retry.request.headers.get('Authorization')).toBe('Bearer new-token');
      retry.flush({ ok: retry.request.url });
    }

    expect(results).toHaveLength(2);
    expect(tokens.token()).toBe('new-token');
  });

  it('reauthenticates once and retries the request after a 401', () => {
    setSession('old-token');
    let result: unknown;

    http.get('/api/v1/reports').subscribe((value) => (result = value));

    const first = httpMock.expectOne('/api/v1/reports');
    expect(first.request.headers.get('Authorization')).toBe('Bearer old-token');
    first.flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });

    const authRequest = httpMock.expectOne('/api/v1/auth/telegram');
    expect(authRequest.request.method).toBe('POST');
    authRequest.flush(authPayload('new-token'));

    const retry = httpMock.expectOne('/api/v1/reports');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer new-token');
    retry.flush({ items: [] });

    expect(result).toEqual({ items: [] });
    expect(tokens.token()).toBe('new-token');
  });

  it('ignores a stale 401 after another request already refreshed the session', () => {
    setSession('old-token');
    const results: unknown[] = [];

    http.get('/api/v1/reports').subscribe((value) => results.push(value));
    http.get('/api/v1/costs').subscribe((value) => results.push(value));

    const first = httpMock.expectOne('/api/v1/reports');
    const second = httpMock.expectOne('/api/v1/costs');
    expect(first.request.headers.get('Authorization')).toBe('Bearer old-token');
    expect(second.request.headers.get('Authorization')).toBe('Bearer old-token');

    first.flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    httpMock.expectOne('/api/v1/auth/telegram').flush(authPayload('new-token'));
    const firstRetry = httpMock.expectOne('/api/v1/reports');
    expect(firstRetry.request.headers.get('Authorization')).toBe('Bearer new-token');
    firstRetry.flush({ items: [] });

    second.flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    httpMock.expectNone('/api/v1/auth/telegram');
    const secondRetry = httpMock.expectOne('/api/v1/costs');
    expect(secondRetry.request.headers.get('Authorization')).toBe('Bearer new-token');
    secondRetry.flush([]);

    expect(tokens.token()).toBe('new-token');
    expect(results).toEqual([{ items: [] }, []]);
  });

  it('does not loop when the retried request is rejected again', () => {
    setSession('old-token');
    let error: unknown;

    http.get('/api/v1/reports').subscribe({ error: (value) => (error = value) });

    httpMock
      .expectOne('/api/v1/reports')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    httpMock.expectOne('/api/v1/auth/telegram').flush(authPayload('new-token'));
    httpMock
      .expectOne('/api/v1/reports')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });

    expect(error).toBeInstanceOf(HttpErrorResponse);
    httpMock.expectNone('/api/v1/auth/telegram');
  });

  it('clears the session and navigates to /error when reauthentication fails', () => {
    setSession('old-token');
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    let error: unknown;

    http.get('/api/v1/reports').subscribe({ error: (value) => (error = value) });

    httpMock
      .expectOne('/api/v1/reports')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    httpMock
      .expectOne('/api/v1/auth/telegram')
      .flush({ title: 'Forbidden' }, { status: 403, statusText: 'Forbidden' });

    expect(error).toBeInstanceOf(HttpErrorResponse);
    expect(tokens.isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith('/error');
  });
});
