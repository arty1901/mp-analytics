import { TestBed } from '@angular/core/testing';
import { TokenStore } from '../auth/token-store';
import { SavedViewsService, savedViewsStorageKey, type SavedView } from './saved-views.service';

function baseInput(
  overrides: Partial<Omit<SavedView, 'id' | 'createdAt' | 'updatedAt' | 'ownerId'>> = {},
) {
  return {
    name: 'GMV по категориям',
    description: 'Последние 30 дней',
    section: 'analytics' as const,
    route: '/analytics',
    queryParams: { metric: 'gmvBought', groupBy: 'category' },
    periodMode: 'relative' as const,
    favorites: false,
    ...overrides,
  };
}

describe('SavedViewsService', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    localStorage.clear();
  });

  function createService(): SavedViewsService {
    return TestBed.inject(SavedViewsService);
  }

  function signIn(id: string): void {
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id, username: 'tester', telegramUserId: 1 },
    });
  }

  it('recalculates relative periods on open and keeps fixed dates', () => {
    const service = createService();
    const relative = service.create(
      baseInput({
        queryParams: {
          from: '2026-11-01',
          to: '2026-11-30',
          marketplace: 'wb',
        },
        periodMode: 'relative',
      }),
    );
    expect(service.resolveQueryParams(relative, '2026-12-29')).toEqual({
      from: '2026-11-30',
      to: '2026-12-29',
      marketplace: 'wb',
    });

    const fixed = service.create(
      baseInput({
        queryParams: { from: '2026-11-01', to: '2026-11-30' },
        periodMode: 'fixed',
      }),
    );
    expect(service.resolveQueryParams(fixed, '2026-12-29')).toEqual({
      from: '2026-11-01',
      to: '2026-11-30',
    });
  });

  it('creates, updates, duplicates and toggles favorites', () => {
    signIn('user-1');
    const service = createService();

    const created = service.create(baseInput());
    expect(created.id).toBeTruthy();
    expect(created.ownerId).toBe('user-1');
    expect(service.views()).toHaveLength(1);
    expect(localStorage.getItem(savedViewsStorageKey('user-1'))).toContain('GMV по категориям');

    service.update(created.id, {
      name: 'Прибыль по категориям',
      queryParams: { metric: 'grossProfit' },
      favorites: true,
    });
    expect(service.views()[0]).toMatchObject({
      name: 'Прибыль по категориям',
      queryParams: { metric: 'grossProfit' },
      favorites: true,
    });
    expect(service.favorites()).toHaveLength(1);

    const copy = service.duplicate(created.id);
    expect(copy).not.toBeNull();
    expect(copy?.id).not.toBe(created.id);
    expect(copy?.name).toBe('Прибыль по категориям (копия)');
    expect(service.views()).toHaveLength(2);
    const secondCopy = service.duplicate(created.id);
    expect(secondCopy?.name).toBe('Прибыль по категориям (копия 2)');

    service.toggleFavorite(created.id);
    expect(service.views().find((view) => view.id === created.id)?.favorites).toBe(false);
  });

  it('removes views and returns null for unknown ids', () => {
    const service = createService();
    const created = service.create(baseInput());

    service.remove(created.id);

    expect(service.views()).toEqual([]);
    expect(service.duplicate('missing')).toBeNull();
    service.update('missing', { name: 'x' });
    service.remove('missing');
  });

  it('persists views across service instances and scopes storage by user', () => {
    signIn('user-1');
    const first = createService();
    first.create(baseInput({ name: 'Первый' }));
    localStorage.removeItem(savedViewsStorageKey('user-1'));
    localStorage.setItem(
      savedViewsStorageKey('user-1'),
      first.views().length > 0
        ? JSON.stringify(first.views())
        : JSON.stringify([
            {
              ...baseInput({ name: 'Первый' }),
              id: 'v1',
              ownerId: 'user-1',
              createdAt: '2026-12-29T00:00:00Z',
              updatedAt: '2026-12-29T00:00:00Z',
            },
          ]),
    );

    const second = createService();
    expect(second.views()).toHaveLength(1);
    expect(second.views()[0]?.name).toBe('Первый');

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    signIn('user-2');
    const other = createService();
    expect(other.views()).toEqual([]);
  });

  it('recovers from corrupted or invalid storage', () => {
    signIn('user-1');
    localStorage.setItem(savedViewsStorageKey('user-1'), '{broken');
    expect(createService().views()).toEqual([]);

    localStorage.setItem(
      savedViewsStorageKey('user-1'),
      JSON.stringify([
        null,
        { id: 'bad-section', name: 'Неверный раздел', section: 'other', route: '/x' },
        { id: 'ok', name: 'Валидное', section: 'overview', route: '/overview', queryParams: {} },
        {
          id: 'minimal',
          name: 'Минимальное',
          section: 'explorer',
          route: '/explorer',
          queryParams: { dataset: 'sku' },
        },
      ]),
    );
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    signIn('user-1');

    const views = createService().views();
    expect(views.map((view) => view.id)).toEqual(['ok', 'minimal']);
    expect(views[0]).toMatchObject({
      description: undefined,
      periodMode: 'relative',
      favorites: false,
      ownerId: 'user-1',
    });
  });
});
