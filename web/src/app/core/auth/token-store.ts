import { Injectable, computed, signal } from '@angular/core';
import type { AuthTokenResponse, UserResponse } from '../api/api.models';

const EXPIRY_SKEW_MS = 30_000;

@Injectable({ providedIn: 'root' })
export class TokenStore {
  private readonly tokenSignal = signal<string | null>(null);
  private readonly expiresAtSignal = signal<string | null>(null);
  private readonly userSignal = signal<UserResponse | null>(null);

  readonly token = this.tokenSignal.asReadonly();
  readonly expiresAt = this.expiresAtSignal.asReadonly();
  readonly user = this.userSignal.asReadonly();
  readonly isAuthenticated = computed(
    () => this.tokenSignal() !== null && this.userSignal() !== null,
  );

  setSession(response: AuthTokenResponse): void {
    this.tokenSignal.set(response.accessToken);
    this.expiresAtSignal.set(response.expiresAt);
    this.userSignal.set(response.user);
  }

  clear(): void {
    this.tokenSignal.set(null);
    this.expiresAtSignal.set(null);
    this.userSignal.set(null);
  }

  hasValidSession(now: number = Date.now()): boolean {
    const token = this.tokenSignal();
    const expiresAt = this.expiresAtSignal();
    if (!token || !expiresAt || !this.userSignal()) {
      return false;
    }

    const expiry = Date.parse(expiresAt);
    return Number.isFinite(expiry) && expiry - now > EXPIRY_SKEW_MS;
  }
}
