import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { TokenStore } from './token-store';

const AUTH_PATH_PREFIX = '/api/v1/auth/';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (isAuthRequest(request.url) || !isSameOriginApiRequest(request.url)) {
    return next(request);
  }

  const tokens = inject(TokenStore);
  const injector = inject(Injector);
  const token = tokens.token();
  const authorized = token ? withToken(request, token) : request;

  return next(authorized).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
        return throwError(() => error);
      }

      const auth = injector.get(AuthService);
      const router = injector.get(Router);
      return auth.reauthenticate(token).pipe(
        catchError(() => {
          const currentToken = tokens.token();
          if (currentToken === null || currentToken === token) {
            tokens.clear();
            void router.navigateByUrl('/error');
          }

          return throwError(() => error);
        }),
        switchMap((newToken) => next(withToken(request, newToken))),
      );
    }),
  );
};

function isAuthRequest(url: string): boolean {
  return url.startsWith(AUTH_PATH_PREFIX) || url === '/api/v1/auth/telegram';
}

function isSameOriginApiRequest(url: string): boolean {
  const base = typeof window !== 'undefined' ? window.location.origin : 'http://localhost';
  try {
    const parsed = new URL(url, base);
    return parsed.origin === base && parsed.pathname.startsWith('/api/');
  } catch {
    return false;
  }
}

function withToken(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}
