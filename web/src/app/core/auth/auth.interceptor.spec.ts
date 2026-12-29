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
import { DEV_AUTH_ENABLED } from './dev-auth';
import { TokenStore } from './token-store';
import { WorkspaceStore } from '../workspace/workspace-store';

const TELEGRAM_INIT_DATA = 'auth_date=1&hash=test';

describe('authInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController | null = null;
  let tokens: TokenStore;
  let router: Router;

  function configure(options: { devAuth: boolean }) {
    window.Telegram = {
      WebApp: {
        initData: TELEGRAM_INIT_DATA,
        ready: vi.fn(),
        expand: vi.fn(),
      },
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: DEV_AUTH_ENABLED, useValue: options.devAuth },
      ],
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStore);
    router = TestBed.inject(Router);
    return httpMock;
  }

  afterEach(() => {
    delete window.Telegram;
    httpMock?.verify();
    httpMock = null;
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
    const httpMock = configure({ devAuth: true });
    setSession('old-token');

    http.get('/api/v1/dashboard/summary').subscribe();

    const request = httpMock.expectOne('/api/v1/dashboard/summary');
    expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
    request.flush({});
  });

  it('does not attach a token to auth endpoints', () => {
    const httpMock = configure({ devAuth: true });
    setSession('old-token');

    http.post('/api/v1/auth/telegram', { initData: 'x' }).subscribe();

    const request = httpMock.expectOne('/api/v1/auth/telegram');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(authPayload('new-token'));
  });

  it('attaches the token to same-origin absolute API URLs only', () => {
    const httpMock = configure({ devAuth: true });
    setSession('old-token');
    const apiUrl = `${window.location.origin}/api/v1/dashboard/summary`;

    http.get(apiUrl).subscribe();

    const request = httpMock.expectOne(apiUrl);
    expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
    request.flush({});
  });

  it('does not attach the token or reauthenticate for external or non-API URLs', () => {
    const httpMock = configure({ devAuth: true });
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

  it('attaches the selected workspace id header to API requests', () => {
    const httpMock = configure({ devAuth: true });
    setSession('old-token');
    const workspace = TestBed.inject(WorkspaceStore);
    workspace.set(
      [
        { workspaceId: 'ws-1', name: 'Основное', role: 'owner' },
        { workspaceId: 'ws-2', name: 'Магазин', role: 'viewer' },
      ],
      'ws-2',
    );

    http.get('/api/v1/dashboard/summary').subscribe();

    const request = httpMock.expectOne('/api/v1/dashboard/summary');
    expect(request.request.headers.get('Authorization')).toBe('Bearer old-token');
    expect(request.request.headers.get('X-Workspace-Id')).toBe('ws-2');
    request.flush({});
  });

  it('does not attach a workspace header to auth endpoints or overwrite an explicit one', () => {
    const httpMock = configure({ devAuth: true });
    setSession('old-token');
    TestBed.inject(WorkspaceStore).set(
      [{ workspaceId: 'ws-2', name: 'Магазин', role: 'viewer' }],
      'ws-2',
    );

    http.post('/api/v1/auth/telegram', { initData: 'x' }).subscribe();
    const authRequest = httpMock.expectOne('/api/v1/auth/telegram');
    expect(authRequest.request.headers.has('X-Workspace-Id')).toBe(false);
    authRequest.flush(authPayload('new-token'));

    http
      .get('/api/v1/costs', {
        headers: { 'X-Workspace-Id': 'ws-explicit' },
      })
      .subscribe();
    const explicitRequest = httpMock.expectOne('/api/v1/costs');
    expect(explicitRequest.request.headers.get('X-Workspace-Id')).toBe('ws-explicit');
    explicitRequest.flush({});
  });

  it('shares one reauthentication request between parallel 401 responses', () => {
    const httpMock = configure({ devAuth: false });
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

  it('reauthenticates through dev auth in development mode', () => {
    const httpMock = configure({ devAuth: true });
    setSession('old-token');
    let result: unknown;

    http.get('/api/v1/reports').subscribe((value) => (result = value));

    httpMock
      .expectOne('/api/v1/reports')
      .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
    const authRequest = httpMock.expectOne('/api/v1/auth/dev');
    expect(authRequest.request.method).toBe('POST');
    authRequest.flush(authPayload('dev-token'));

    const retry = httpMock.expectOne('/api/v1/reports');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer dev-token');
    retry.flush({ items: ['dev'] });

    expect(result).toEqual({ items: ['dev'] });
    expect(tokens.token()).toBe('dev-token');
    httpMock.expectNone('/api/v1/auth/telegram');
  });

  it('reauthenticates once and retries the request after a 401', () => {
    const httpMock = configure({ devAuth: false });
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
    const httpMock = configure({ devAuth: false });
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
    const httpMock = configure({ devAuth: false });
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
    const httpMock = configure({ devAuth: false });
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
