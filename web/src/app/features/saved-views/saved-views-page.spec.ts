import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { SavedViewsService, type SavedViewInput } from '../../core/saved-views/saved-views.service';
import { SavedViewsPage } from './saved-views-page';

describe('SavedViewsPage', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-27T10:00:00Z'));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SavedViewsPage],
      providers: [provideRouter([])],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    localStorage.clear();
  });

  function createView(
    service: SavedViewsService,
    input: Partial<SavedViewInput> & { name: string },
  ) {
    const view = service.create({
      section: 'overview',
      route: '/overview',
      queryParams: {},
      periodMode: 'fixed',
      favorites: false,
      ...input,
    });
    return view;
  }

  function cardNames(element: HTMLElement): string[] {
    return Array.from(element.querySelectorAll('.saved-view-card .saved-view-title')).map(
      (node) => node.textContent?.trim() ?? '',
    );
  }

  function cardByName(element: HTMLElement, name: string): HTMLElement {
    return Array.from(element.querySelectorAll<HTMLElement>('.saved-view-card')).find(
      (card) => card.querySelector('.saved-view-title')?.textContent?.trim() === name,
    )!;
  }

  it('shows saved views with metadata, search, section/favorites filters and sorting', () => {
    const service = TestBed.inject(SavedViewsService);
    createView(service, {
      name: 'Продажи WB',
      description: 'Основные KPI',
      section: 'overview',
      route: '/overview',
      queryParams: { from: '2026-12-01', to: '2026-12-15', marketplace: 'wb' },
      favorites: true,
    });
    vi.setSystemTime(new Date('2026-12-27T11:00:00Z'));
    createView(service, {
      name: 'Реклама Ozon',
      section: 'analytics',
      route: '/analytics',
      queryParams: { metric: 'grossProfit', groupBy: 'category', chartType: 'area' },
      periodMode: 'relative',
    });
    vi.setSystemTime(new Date('2026-12-27T12:00:00Z'));
    createView(service, {
      name: 'SKU таблицы',
      section: 'explorer',
      route: '/explorer',
      dataset: 'sku',
      queryParams: { dataset: 'sku', search: 'худи' },
    });

    const fixture = TestBed.createComponent(SavedViewsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent?.trim()).toBe('Сохранённые представления');
    expect(cardNames(element)).toEqual(['SKU таблицы', 'Реклама Ozon', 'Продажи WB']);
    const salesCard = cardByName(element, 'Продажи WB');
    expect(salesCard.textContent).toContain('Основные KPI');
    expect(salesCard.querySelector('.saved-view-section')?.textContent).toContain('Обзор');
    expect(salesCard.querySelector('.saved-view-chips')?.textContent).toContain(
      'Период: 01.12.2026 – 15.12.2026',
    );
    expect(salesCard.querySelector('.saved-view-chips')?.textContent).toContain('Маркетплейс: WB');
    expect(salesCard.textContent).toContain('Фиксированные даты');
    expect(salesCard.querySelector('.saved-view-meta')?.textContent).toContain('Обновлено');
    expect(salesCard.querySelector('.saved-view-rename')?.textContent).toContain('Изменить');
    expect(
      salesCard
        .querySelector<HTMLButtonElement>('.saved-view-favorite')
        ?.getAttribute('aria-pressed'),
    ).toBe('true');

    const adsCard = cardByName(element, 'Реклама Ozon');
    expect(adsCard.querySelector('.saved-view-section')?.textContent).toContain('Аналитика');
    expect(adsCard.querySelector('.saved-view-chips')?.textContent).toContain(
      'Показатель: Валовая прибыль',
    );
    expect(adsCard.querySelector('.saved-view-chips')?.textContent).toContain(
      'График: с областями',
    );
    expect(adsCard.querySelector('.saved-view-meta')?.textContent).toContain(
      'Период пересчитывается при открытии',
    );

    const explorerCard = cardByName(element, 'SKU таблицы');
    expect(explorerCard.querySelector('.saved-view-section')?.textContent).toContain(
      'Таблицы данных',
    );
    expect(explorerCard.querySelector('.saved-view-chips')?.textContent).toContain(
      'Набор данных: Продажи и прибыль по SKU',
    );

    const search = element.querySelector<HTMLInputElement>('.saved-views-search')!;
    search.value = 'ozon';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['Реклама Ozon']);
    search.value = 'KPI';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['Продажи WB']);
    search.value = '';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const sectionSelect = element.querySelector<HTMLSelectElement>('.saved-views-section')!;
    sectionSelect.value = 'analytics';
    sectionSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['Реклама Ozon']);
    expect(element.querySelector('.saved-view-chips')?.textContent).toContain(
      'Группировка: по категориям',
    );
    sectionSelect.value = 'explorer';
    sectionSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['SKU таблицы']);
    sectionSelect.value = 'all';
    sectionSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cardNames(element)).toHaveLength(3);

    const favorites = element.querySelector<HTMLInputElement>('.saved-views-favorites')!;
    favorites.checked = true;
    favorites.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['Продажи WB']);
    favorites.checked = false;
    favorites.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const sortSelect = element.querySelector<HTMLSelectElement>('.saved-views-sort')!;
    sortSelect.value = 'name';
    sortSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cardNames(element)).toEqual(['Продажи WB', 'Реклама Ozon', 'SKU таблицы']);

    const adsFavorite = cardByName(element, 'Реклама Ozon').querySelector<HTMLButtonElement>(
      '.saved-view-favorite',
    )!;
    expect(adsFavorite.getAttribute('aria-pressed')).toBe('false');
    adsFavorite.click();
    fixture.detectChanges();
    expect(service.views().find((view) => view.name === 'Реклама Ozon')?.favorites).toBe(true);
    expect(
      cardByName(element, 'Реклама Ozon')
        .querySelector('.saved-view-favorite')
        ?.getAttribute('aria-pressed'),
    ).toBe('true');
  });

  it('opens, duplicates, renames and deletes views with confirmation', async () => {
    const service = TestBed.inject(SavedViewsService);
    createView(service, {
      name: 'Исходное',
      route: '/overview',
      queryParams: { marketplace: 'wb' },
    });
    const navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(SavedViewsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('.saved-view-open')!.click();
    expect(navigateSpy).toHaveBeenCalledWith(['/overview'], {
      queryParams: { marketplace: 'wb' },
    });

    element.querySelector<HTMLButtonElement>('.saved-view-duplicate')!.click();
    fixture.detectChanges();
    expect(service.views()).toHaveLength(2);
    expect(service.views().some((view) => view.name === 'Исходное (копия)')).toBe(true);
    expect(element.querySelector('.saved-views-status')?.textContent).toContain('копия');

    const original = cardByName(element, 'Исходное');
    original.querySelector<HTMLButtonElement>('.saved-view-rename')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('[role="dialog"] h2')?.textContent).toContain(
      'Изменить представление',
    );
    const nameInput = element.querySelector<HTMLInputElement>('.saved-view-name')!;
    expect(nameInput.value).toBe('Исходное');
    nameInput.value = 'Новое имя';
    nameInput.dispatchEvent(new Event('input'));
    element.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(service.views().some((view) => view.name === 'Новое имя')).toBe(true);
    expect(element.querySelector('[role="dialog"]')).toBeNull();
    expect(cardNames(element)).toContain('Новое имя');

    const renamed = cardByName(element, 'Новое имя');
    renamed.querySelector<HTMLButtonElement>('.saved-view-delete')!.click();
    fixture.detectChanges();
    expect(renamed.querySelector('.saved-view-confirm')).not.toBeNull();
    renamed.querySelector<HTMLButtonElement>('.saved-view-confirm-cancel')!.click();
    fixture.detectChanges();
    expect(service.views()).toHaveLength(2);

    cardByName(element, 'Новое имя')
      .querySelector<HTMLButtonElement>('.saved-view-delete')!
      .click();
    fixture.detectChanges();
    cardByName(element, 'Новое имя')
      .querySelector<HTMLButtonElement>('.saved-view-confirm-delete')!
      .click();
    fixture.detectChanges();
    expect(service.views()).toHaveLength(1);
    expect(service.views().some((view) => view.name === 'Новое имя')).toBe(false);
    expect(element.querySelector('.saved-views-status')?.textContent).toContain('удалено');
  });

  it('recalculates relative period dates when opening a saved view', () => {
    const service = TestBed.inject(SavedViewsService);
    createView(service, {
      name: 'Последние 30 дней',
      route: '/overview',
      queryParams: {
        from: '2026-11-01',
        to: '2026-11-30',
        marketplace: 'wb',
      },
      periodMode: 'relative',
    });
    const navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(SavedViewsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';

    expect(text).toContain('Период: последние 30 дней');
    expect(text).toContain('Период пересчитывается при открытии');

    element.querySelector<HTMLButtonElement>('.saved-view-open')!.click();

    expect(navigateSpy).toHaveBeenCalledWith(['/overview'], {
      queryParams: {
        from: '2026-11-28',
        to: '2026-12-27',
        marketplace: 'wb',
      },
    });
  });

  it('formats saved query parameters in readable Russian with date preferences', () => {
    const service = TestBed.inject(SavedViewsService);
    TestBed.inject(PreferencesService).update({ dateFormat: 'yyyy-MM-dd' });
    createView(service, {
      name: 'Стоки WB',
      section: 'explorer',
      route: '/explorer',
      dataset: 'stocks',
      queryParams: {
        dataset: 'stocks',
        from: '2026-12-01',
        to: '2026-12-15',
        marketplace: 'wb',
        density: 'compact',
        sort: 'lostSalesUnits:desc,category:asc',
        hidden: 'cogs,warehouses',
      },
      periodMode: 'fixed',
    });
    const fixture = TestBed.createComponent(SavedViewsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';

    expect(text).toContain('Таблицы данных');
    expect(text).toContain('Период: 2026-12-01 – 2026-12-15');
    expect(text).toContain('Набор данных: Стоки и OOS');
    expect(text).toContain('Плотность: компактная');
    expect(text).toContain('Сортировка: Упущенные продажи ↓, Категория ↑');
    expect(text).toContain('Скрытые колонки: Себестоимость, Склады');
  });

  it('shows an empty state with section links and a no-results reset state', () => {
    const service = TestBed.inject(SavedViewsService);
    const fixture = TestBed.createComponent(SavedViewsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const empty = element.querySelector('.saved-views-empty');
    expect(empty?.textContent).toContain('Сохранённых представлений пока нет');
    expect(empty?.textContent).toContain('Таблицы данных');
    expect(empty?.querySelector<HTMLAnchorElement>('a[href="/overview"]')).not.toBeNull();
    expect(empty?.querySelector<HTMLAnchorElement>('a[href="/analytics"]')).not.toBeNull();
    expect(empty?.querySelector<HTMLAnchorElement>('a[href="/explorer"]')).not.toBeNull();

    createView(service, { name: 'Обзор продаж' });
    fixture.detectChanges();
    expect(element.querySelectorAll('.saved-view-card')).toHaveLength(1);

    const search = element.querySelector<HTMLInputElement>('.saved-views-search')!;
    search.value = 'неттакого';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(element.querySelector('.saved-views-no-results')?.textContent).toContain(
      'Ничего не найдено',
    );
    element.querySelector<HTMLButtonElement>('.saved-views-reset')!.click();
    fixture.detectChanges();
    expect(element.querySelectorAll('.saved-view-card')).toHaveLength(1);
    expect(search.value).toBe('');
  });
});
