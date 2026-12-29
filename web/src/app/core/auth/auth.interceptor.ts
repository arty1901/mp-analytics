import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { TokenStore } from './token-store';
import { WorkspaceStore } from '../workspace/workspace-store';

const AUTH_PATH_PREFIX = '/api/v1/auth/';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (isAuthRequest(request.url) || !isSameOriginApiRequest(request.url)) {
    return next(request);
  }

  const tokens = inject(TokenStore);
  const workspace = inject(WorkspaceStore);
  const injector = inject(Injector);
  const token = tokens.token();
  const authorized = token
    ? withAuthHeaders(request, token, workspace.currentWorkspaceId())
    : request;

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
        switchMap((newToken) =>
          next(withAuthHeaders(request, newToken, workspace.currentWorkspaceId())),
        ),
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

function withAuthHeaders(
  request: HttpRequest<unknown>,
  token: string,
  workspaceId: string | null,
): HttpRequest<unknown> {
  const headers: Record<string, string> = { Authorization: `Bearer ${token}` };
  if (workspaceId && !request.headers.has('X-Workspace-Id')) {
    headers['X-Workspace-Id'] = workspaceId;
  }
  return request.clone({ setHeaders: headers });
}
