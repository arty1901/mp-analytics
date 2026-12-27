import { TestBed } from '@angular/core/testing';
import { TokenStore } from './token-store';

describe('TokenStore', () => {
  let store: TokenStore;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    store = TestBed.inject(TokenStore);
  });

  it('starts empty', () => {
    expect(store.token()).toBeNull();
    expect(store.user()).toBeNull();
    expect(store.isAuthenticated()).toBe(false);
    expect(store.hasValidSession()).toBe(false);
  });

  it('stores session and validates its expiry with a safety skew', () => {
    const expiresAt = new Date(Date.now() + 60 * 60 * 1000).toISOString();

    store.setSession({
      accessToken: 'jwt-token',
      expiresAt,
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });

    expect(store.token()).toBe('jwt-token');
    expect(store.expiresAt()).toBe(expiresAt);
    expect(store.user()?.username).toBe('dev');
    expect(store.isAuthenticated()).toBe(true);
    expect(store.hasValidSession()).toBe(true);
    expect(store.hasValidSession(Date.parse(expiresAt) - 10_000)).toBe(false);

    store.clear();

    expect(store.token()).toBeNull();
    expect(store.expiresAt()).toBeNull();
    expect(store.user()).toBeNull();
    expect(store.isAuthenticated()).toBe(false);
  });
});
