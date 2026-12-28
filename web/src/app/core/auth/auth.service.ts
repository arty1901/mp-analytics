import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, finalize, map, of, shareReplay, tap, throwError } from 'rxjs';
import type { AuthTokenResponse } from '../api/api.models';
import { TelegramService } from '../telegram/telegram.service';
import { TokenStore } from './token-store';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly telegram = inject(TelegramService);
  private readonly tokens = inject(TokenStore);
  private pending: Observable<AuthTokenResponse> | null = null;

  ensureAuthenticated(): Observable<boolean> {
    if (this.tokens.hasValidSession()) {
      return of(true);
    }

    if (!this.telegram.isMiniApp()) {
      return of(false);
    }

    return this.signIn().pipe(
      map(() => true),
      catchError(() => of(false)),
    );
  }

  signIn(): Observable<AuthTokenResponse> {
    if (this.pending) {
      return this.pending;
    }

    const initData = this.telegram.initData;
    const request$ = this.http
      .post<AuthTokenResponse>('/api/v1/auth/telegram', { initData })
      .pipe(tap((response) => this.tokens.setSession(response)));

    this.pending = request$.pipe(
      catchError((error: unknown) => {
        this.tokens.clear();
        return throwError(() => error);
      }),
      finalize(() => {
        this.pending = null;
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );

    return this.pending;
  }

  reauthenticate(failedToken?: string | null): Observable<string> {
    const currentToken = this.tokens.token();
    if (
      failedToken !== undefined &&
      currentToken !== null &&
      currentToken !== failedToken &&
      this.tokens.hasValidSession()
    ) {
      return of(currentToken);
    }

    this.tokens.clear();
    return this.signIn().pipe(map((response) => response.accessToken));
  }

  signOut(): void {
    this.tokens.clear();
  }
}
