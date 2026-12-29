import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, type ParamMap } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { vi } from 'vitest';
import type {
  AssortmentResponse,
  CostHistory,
  FinanceResponse,
  MarketplaceMetrics,
  PnlMetrics,
  StocksResponse,
  SummaryResponse,
} from '../../core/api/api.models';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import { ExplorerPage } from './explorer-page';

function pnl(overrides: Partial<PnlMetrics> = {}): PnlMetrics {
  return {
    gmvOrdered: 0,
    gmvBought: 0,
    orders: 0,
    buyouts: 0,
    cancellations: 0,
    returns: 0,
    unitsOrdered: 0,
    unitsBought: 0,
    averageCheck: 0,
    cogs: 0,
    grossProfit: 0,
    grossMarginPercent: null,
    unitsWithoutCost: 0,
    cogsComplete: true,
    ...overrides,
  };
}

function createSummary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    current: pnl(),
    previous: pnl(),
    byMarketplace: [] as MarketplaceMetrics[],
    series: [],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-01',
        title: 'Футболка',
        category: 'Одежда',
        metrics: pnl({
          orders: 5,
          buyouts: 4,
          gmvBought: 500,
          cogs: 200,
          grossProfit: 150,
          grossMarginPercent: 30,
          averageCheck: 100,
        }),
      },
      {
        productId: 'p2',
        marketplace: 'ozon',
        vendorCode: 'HUD-02',
        title: 'Худи',
        category: 'Одежда',
        metrics: pnl({
          orders: 7,
          buyouts: 6,
          gmvBought: 700,
          cogs: 300,
          grossProfit: 300,
          grossMarginPercent: 42.85,
          averageCheck: 100,
        }),
      },
      {
        productId: 'p3',
        marketplace: 'wb',
        vendorCode: 'SHO-03',
        title: 'Кеды',
        category: 'Обувь',
        metrics: pnl({
          orders: 4,
          buyouts: 3,
          gmvBought: 500,
          cogs: 250,
          grossProfit: 100,
          grossMarginPercent: 20,
          averageCheck: 125,
        }),
      },
      {
        productId: 'p4',
        marketplace: 'ozon',
        vendorCode: 'ACC-04',
        title: 'Ремень',
        category: 'Аксессуары',
        metrics: pnl({
          orders: 2,
          buyouts: 2,
          gmvBought: 200,
          cogs: 80,
          grossProfit: 80,
          grossMarginPercent: 40,
          averageCheck: 100,
        }),
      },
    ],
    byCategory: [],
    notAvailable: [],
    ...overrides,
  };
}

function manyRowsSummary(count: number): SummaryResponse {
  const base = createSummary();
  const first = base.bySku[0]!;
  return createSummary({
    bySku: Array.from({ length: count }, (_, index) => ({
      ...first,
      productId: `p-${index}`,
      vendorCode: `SKU-${String(index + 1).padStart(3, '0')}`,
      title: `Товар ${index + 1}`,
      category: index % 2 === 0 ? 'Одежда' : 'Обувь',
      metrics: pnl({
        gmvBought: index + 1,
        grossProfit: Math.round((index + 1) / 2),
        orders: 1,
      }),
    })),
  });
}

function createAssortment(overrides: Partial<AssortmentResponse> = {}): AssortmentResponse {
  return {
    bySku: [
      {
        productId: 'a1',
        marketplace: 'wb',
        vendorCode: 'ABC-01',
        title: 'Платье',
        category: 'Одежда',
        gmvBought: 900,
        cogs: 300,
        grossProfit: 600,
        grossMarginPercent: 66.7,
        gmvSharePercent: 80,
        grossProfitSharePercent: 85,
        unitsBought: 9,
        unitsWithoutCost: 0,
        cogsComplete: true,
        abcRevenue: 'A',
        abcProfit: 'A',
        xyz: 'X',
        coefficientOfVariationPercent: 10,
        latestStock: 5,
        deadStock: false,
        isNew: true,
      },
      {
        productId: 'a2',
        marketplace: 'ozon',
        vendorCode: 'ABC-02',
        title: 'Худи',
        category: 'Одежда',
        gmvBought: 400,
        cogs: 150,
        grossProfit: 250,
        grossMarginPercent: 62.5,
        gmvSharePercent: 20,
        grossProfitSharePercent: 15,
        unitsBought: 4,
        unitsWithoutCost: 0,
        cogsComplete: true,
        abcRevenue: 'B',
        abcProfit: 'B',
        xyz: 'Y',
        coefficientOfVariationPercent: 24,
        latestStock: 2,
        deadStock: false,
        isNew: false,
      },
    ],
    categories: ['Одежда', 'Обувь'],
    ...overrides,
  } as AssortmentResponse;
}

function createStocks(overrides: Partial<StocksResponse> = {}): StocksResponse {
  return {
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-01',
        title: 'Футболка',
        category: 'Одежда',
        stockKnown: true,
        currentStock: 12,
        daysOfCover: 4.5,
        turnoverDays: 8.2,
        avgDailySales: 2.4,
        oosDays: 1,
        observedDays: 7,
        lostSalesUnits: 3,
        lostSalesEstimate: 1500,
        gmvBought: 400,
        cogs: 120,
        stockValue: 2000,
        stockUnitsWithoutCost: 0,
        cogsComplete: true,
        warehouses: [{ warehouse: 'Коледино', quantity: 12, oosDays: 1, observedDays: 7 }],
      },
    ],
    categories: ['Одежда'],
    ...overrides,
  } as unknown as StocksResponse;
}

function createFinance(overrides: Partial<FinanceResponse> = {}): FinanceResponse {
  return {
    operations: [
      {
        operationDate: '2026-12-27',
        marketplace: 'wb',
        operationType: 'sale',
        operationTypeLabel: 'Продажа',
        orderNumber: 'ORD-1',
        vendorCode: 'TSH-01',
        amount: 1000,
      },
    ],
    categories: ['Одежда'],
    ...overrides,
  } as unknown as FinanceResponse;
}

const costsFixture: CostHistory[] = [
  {
    id: 'cost-1',
    sku: 'COST-SKU',
    cost: 100,
    packagingCost: 10,
    otherCosts: 5,
    totalUnitCost: 115,
    effectiveFrom: '2026-12-01',
    note: 'Партия 1',
    createdBy: 'user-1',
    createdAt: '2026-11-30T10:00:00Z',
    updatedAt: null,
  },
];

describe('ExplorerPage', () => {
  let http: HttpTestingController;
  let queryParamMap$: BehaviorSubject<ParamMap> | null = null;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-27T22:30:00Z'));
    localStorage.clear();
    configurePage();
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    http.verify();
    localStorage.clear();
  });

  function configurePage(queryParams: Record<string, string> = {}): void {
    queryParamMap$ = new BehaviorSubject(convertToParamMap(queryParams));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [ExplorerPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { queryParamMap: queryParamMap$.value },
            queryParamMap: queryParamMap$,
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  }

  async function createPage(): Promise<ComponentFixture<ExplorerPage>> {
    const fixture = TestBed.createComponent(ExplorerPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  async function loadSummary(
    fixture: ComponentFixture<ExplorerPage>,
    data = createSummary(),
  ): Promise<void> {
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/dashboard/summary' &&
          request.params.get('from') === data.from &&
          request.params.get('to') === data.to,
      )
      .flush(data);
    fixture.detectChanges();
    await fixture.whenStable();
  }

  function headerLabels(element: HTMLElement): string[] {
    return Array.from(element.querySelectorAll('.explorer-header-cell')).map(
      (cell) => cell.textContent?.trim() ?? '',
    );
  }

  function rowLabels(element: HTMLElement): string[] {
    return Array.from(element.querySelectorAll('.explorer-row')).map(
      (row) => row.querySelector('.explorer-cell')?.textContent?.trim() ?? '',
    );
  }

  function findSortButton(element: HTMLElement, label: string): HTMLButtonElement {
    return Array.from(element.querySelectorAll<HTMLButtonElement>('.explorer-sort-button')).find(
      (button) => button.textContent?.includes(label),
    )!;
  }

  it('loads the SKU dataset, searches, sorts, opens details, exports CSV and saves a view', async () => {
    const fixture = await createPage();
    const request = http.expectOne((req) => req.url === '/api/v1/dashboard/summary');
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    expect(request.request.params.has('marketplace')).toBe(false);
    request.flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent?.trim()).toBe('Таблицы данных');
    expect(element.querySelector('.page-description')?.textContent).toContain(
      'поиском, фильтрами, сортировкой и экспортом CSV',
    );
    expect(element.querySelector<HTMLSelectElement>('.explorer-dataset')?.value).toBe('sku');
    expect(headerLabels(element)).toEqual(
      expect.arrayContaining(['SKU', 'Название', 'Категория', 'GMV выкупленный, ₽']),
    );
    expect(rowLabels(element)).toEqual(['TSH-01', 'HUD-02', 'SHO-03', 'ACC-04']);
    expect(element.querySelector('.explorer-table')?.getAttribute('role')).toBe('grid');

    const search = element.querySelector<HTMLInputElement>('.explorer-search')!;
    search.value = 'худи';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(rowLabels(element)).toEqual(['HUD-02']);
    expect(element.querySelector('.explorer-chip')?.textContent).toContain('Поиск: худи');
    element.querySelector<HTMLButtonElement>('button[aria-label="Сбросить поиск"]')!.click();
    fixture.detectChanges();
    expect(rowLabels(element)).toHaveLength(4);
    expect(search.value).toBe('');

    const gmvSort = findSortButton(element, 'GMV выкупленный, ₽');
    gmvSort.click();
    fixture.detectChanges();
    expect(rowLabels(element)).toEqual(['ACC-04', 'TSH-01', 'SHO-03', 'HUD-02']);
    expect(gmvSort.closest('.explorer-header-cell')?.getAttribute('aria-sort')).toBe('ascending');
    gmvSort.click();
    fixture.detectChanges();
    expect(rowLabels(element)).toEqual(['HUD-02', 'TSH-01', 'SHO-03', 'ACC-04']);
    expect(gmvSort.closest('.explorer-header-cell')?.getAttribute('aria-sort')).toBe('descending');

    const categorySort = findSortButton(element, 'Категория');
    categorySort.dispatchEvent(new MouseEvent('click', { bubbles: true, shiftKey: true }));
    fixture.detectChanges();
    expect(rowLabels(element)).toEqual(['HUD-02', 'SHO-03', 'TSH-01', 'ACC-04']);
    expect(categorySort.closest('.explorer-header-cell')?.getAttribute('aria-sort')).toBe('other');

    element.querySelector<HTMLElement>('.explorer-row')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const drawer = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(drawer).not.toBeNull();
    expect(drawer.textContent).toContain('HUD-02');
    expect(drawer.textContent).toContain('Название');
    expect(drawer.textContent).toContain('Худи');
    expect(
      drawer.querySelector<HTMLAnchorElement>('.explorer-analytics-link')?.getAttribute('href'),
    ).toContain('/analytics');
    expect(drawer.querySelector('.explorer-analytics-link')?.textContent).toContain(
      'Открыть в аналитике',
    );
    drawer.querySelector<HTMLButtonElement>('.drawer-close')!.click();
    fixture.detectChanges();
    expect(element.querySelector('[role="dialog"]')).toBeNull();

    const originalCreate = Object.getOwnPropertyDescriptor(URL, 'createObjectURL');
    let capturedBlob: Blob | null = null;
    const createObjectURL = vi.fn((blob: Blob) => {
      capturedBlob = blob;
      return 'blob:csv';
    });
    Object.defineProperty(URL, 'createObjectURL', {
      value: createObjectURL,
      configurable: true,
      writable: true,
    });
    let downloadedName = '';
    const clickSpy = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      downloadedName = this.download;
    });
    try {
      element.querySelector<HTMLButtonElement>('.explorer-csv')!.click();
      fixture.detectChanges();
      expect(createObjectURL).toHaveBeenCalledTimes(1);
      expect(downloadedName).toBe('explorer-sku.csv');
      const bytes = new Uint8Array(await capturedBlob!.arrayBuffer());
      expect(Array.from(bytes.slice(0, 3))).toEqual([0xef, 0xbb, 0xbf]);
      const csv = new TextDecoder().decode(bytes.slice(3));
      expect(csv).toContain('SKU,Название,Категория');
      expect(csv).toContain('HUD-02,Худи,Одежда');
    } finally {
      clickSpy.mockRestore();
      if (originalCreate) {
        Object.defineProperty(URL, 'createObjectURL', originalCreate);
      } else {
        Reflect.deleteProperty(URL, 'createObjectURL');
      }
    }

    element.querySelector<HTMLButtonElement>('.save-view-button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const nameInput = element.querySelector<HTMLInputElement>('.saved-view-name')!;
    nameInput.value = 'Мои SKU';
    nameInput.dispatchEvent(new Event('input'));
    element.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    const views = TestBed.inject(SavedViewsService).views();
    expect(views).toHaveLength(1);
    expect(views[0]).toMatchObject({
      name: 'Мои SKU',
      section: 'explorer',
      route: '/explorer',
      dataset: 'sku',
      queryParams: {
        dataset: 'sku',
        from: '2026-11-29',
        to: '2026-12-28',
        density: 'standard',
        sort: 'gmvBought:desc,category:asc',
      },
    });
  });

  it('paginates, resets paging on search, manages columns, grouping and density', async () => {
    const fixture = await createPage();
    await loadSummary(fixture, manyRowsSummary(120));
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.explorer-page-status')?.textContent).toContain(
      'Страница 1 из 3',
    );
    expect(element.querySelector('.explorer-page-status')?.textContent).toContain('1–50 из 120');
    expect(element.querySelectorAll('.explorer-row').length).toBeLessThan(50);

    element.querySelector<HTMLButtonElement>('.explorer-page-next')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.explorer-page-status')?.textContent).toContain(
      'Страница 2 из 3',
    );

    const search = element.querySelector<HTMLInputElement>('.explorer-search')!;
    search.value = 'одежда';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(element.querySelector('.explorer-page-status')?.textContent).toContain('Страница 1 из');
    search.value = '';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    element.querySelector<HTMLButtonElement>('.explorer-columns-toggle')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.explorer-columns-panel')).not.toBeNull();
    const titleRow = Array.from(element.querySelectorAll<HTMLElement>('.explorer-column-row')).find(
      (row) => row.textContent?.includes('Название'),
    )!;
    const titleCheckbox = titleRow.querySelector<HTMLInputElement>('.column-toggle')!;
    titleCheckbox.checked = false;
    titleCheckbox.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(headerLabels(element).some((label) => label.includes('Название'))).toBe(false);

    element
      .querySelector<HTMLButtonElement>('button[aria-label="Закрепить колонку: Категория"]')!
      .click();
    fixture.detectChanges();
    const pinnedHeaders = Array.from(element.querySelectorAll('.explorer-header-cell.pinned')).map(
      (cell) => cell.textContent?.trim() ?? '',
    );
    expect(pinnedHeaders.some((label) => label.includes('SKU'))).toBe(true);
    expect(pinnedHeaders.some((label) => label.includes('Категория'))).toBe(true);

    const skuHeader = Array.from(
      element.querySelectorAll<HTMLElement>('.explorer-header-cell'),
    ).find((cell) => cell.textContent?.includes('SKU'))!;
    const initialWidth = Number.parseFloat(skuHeader.style.width);
    const handle = skuHeader.querySelector<HTMLElement>('.col-resize-handle')!;
    handle.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, clientX: 100 }));
    document.dispatchEvent(new MouseEvent('mousemove', { bubbles: true, clientX: 160 }));
    document.dispatchEvent(new MouseEvent('mouseup', { bubbles: true }));
    fixture.detectChanges();
    expect(Number.parseFloat(skuHeader.style.width)).toBe(initialWidth + 60);

    const groupSelect = element.querySelector<HTMLSelectElement>('.explorer-group')!;
    groupSelect.value = 'category';
    groupSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    const groups = Array.from(element.querySelectorAll<HTMLElement>('.explorer-group-header'));
    expect(groups).toHaveLength(2);
    expect(groups[0]?.textContent).toContain('Одежда');
    expect(groups[0]?.textContent).toContain('60 строк');
    expect(groups[0]?.textContent).toContain('GMV выкупленный, ₽');

    const densitySelect = element.querySelector<HTMLSelectElement>('.explorer-density')!;
    densitySelect.value = 'compact';
    densitySelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.querySelector('.explorer-scroll')?.getAttribute('data-density')).toBe('compact');
    expect(element.querySelector<HTMLElement>('.explorer-row')?.style.height).toBe('36px');
  });

  it('switches datasets, applies chips and filters rows client-side', async () => {
    const fixture = await createPage();
    await loadSummary(fixture);
    const element = fixture.nativeElement as HTMLElement;
    const datasetSelect = element.querySelector<HTMLSelectElement>('.explorer-dataset')!;

    datasetSelect.value = 'assortment';
    datasetSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const assortmentRequest = http.expectOne(
      (request) => request.url === '/api/v1/dashboard/assortment',
    );
    expect(assortmentRequest.request.params.get('from')).toBe('2026-11-29');
    assortmentRequest.flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(headerLabels(element).some((label) => label.includes('ABC (выручка)'))).toBe(true);
    expect(rowLabels(element)).toEqual(['ABC-01', 'ABC-02']);

    datasetSelect.value = 'stocks';
    datasetSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    http.expectOne((request) => request.url === '/api/v1/dashboard/stocks').flush(createStocks());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(headerLabels(element).some((label) => label.includes('OOS, дн.'))).toBe(true);
    expect(rowLabels(element)).toEqual(['TSH-01']);

    datasetSelect.value = 'finance-operations';
    datasetSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    http.expectOne((request) => request.url === '/api/v1/dashboard/finance').flush(createFinance());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(headerLabels(element).some((label) => label.includes('Тип операции'))).toBe(true);
    expect(element.querySelector('.explorer-row')?.textContent).toContain('Продажа');

    datasetSelect.value = 'costs';
    datasetSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    http.expectOne((request) => request.url === '/api/v1/costs').flush(costsFixture);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(headerLabels(element).some((label) => label.includes('Себестоимость, ₽'))).toBe(true);
    expect(rowLabels(element)).toEqual(['COST-SKU']);

    datasetSelect.value = 'sku';
    datasetSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    await loadSummary(fixture);
    const marketplace = element.querySelector<HTMLSelectElement>('.explorer-marketplace')!;
    marketplace.value = 'wb';
    marketplace.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const filteredSummary = http.expectOne(
      (request) =>
        request.url === '/api/v1/dashboard/summary' && request.params.get('marketplace') === 'wb',
    );
    filteredSummary.flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(rowLabels(element)).toEqual(['TSH-01', 'SHO-03']);
    expect(element.querySelector('.explorer-chip')?.textContent).toContain('Маркетплейс: WB');

    const category = element.querySelector<HTMLSelectElement>('.explorer-category')!;
    category.value = 'Одежда';
    category.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    http.expectNone((request) => request.url === '/api/v1/dashboard/summary');
    expect(rowLabels(element)).toEqual(['TSH-01']);
    expect(element.querySelector('.explorer-chips')?.textContent).toContain('Категория: Одежда');

    element.querySelector<HTMLButtonElement>('button[aria-label="Сбросить маркетплейс"]')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const reloaded = http.expectOne((request) => request.url === '/api/v1/dashboard/summary');
    reloaded.flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(rowLabels(element)).toEqual(['TSH-01', 'HUD-02']);

    element.querySelector<HTMLButtonElement>('button[aria-label="Сбросить категорию"]')!.click();
    fixture.detectChanges();
    expect(rowLabels(element)).toHaveLength(4);
    expect(element.querySelector('.explorer-chips')).toBeNull();
  });

  it('shows error with retry, no-results reset and empty dataset states', async () => {
    const fixture = await createPage();
    const element = fixture.nativeElement as HTMLElement;
    http
      .expectOne((request) => request.url === '/api/v1/dashboard/summary')
      .flush(
        { title: 'Сервис временно недоступен' },
        { status: 503, statusText: 'Service Unavailable' },
      );
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.explorer-error')?.textContent).toContain(
      'Сервис временно недоступен',
    );

    element.querySelector<HTMLButtonElement>('.explorer-retry')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    await loadSummary(fixture);
    expect(rowLabels(element)).toHaveLength(4);

    const search = element.querySelector<HTMLInputElement>('.explorer-search')!;
    search.value = 'неттакого';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(element.querySelector('.explorer-no-results')?.textContent).toContain(
      'Ничего не найдено',
    );
    element.querySelector<HTMLButtonElement>('.explorer-reset')!.click();
    fixture.detectChanges();
    expect(rowLabels(element)).toHaveLength(4);
    expect(search.value).toBe('');

    configurePage();
    const emptyFixture = await createPage();
    const emptyElement = emptyFixture.nativeElement as HTMLElement;
    http
      .expectOne((request) => request.url === '/api/v1/dashboard/summary')
      .flush(createSummary({ bySku: [] }));
    emptyFixture.detectChanges();
    await emptyFixture.whenStable();
    expect(emptyElement.querySelector('.explorer-empty')?.textContent).toContain(
      'Нет данных в наборе',
    );
  });

  it('hydrates dataset, filters, grouping, density, sort and hidden columns from query params', async () => {
    configurePage({
      dataset: 'assortment',
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
      category: 'Одежда',
      search: 'худи',
      groupBy: 'category',
      density: 'compact',
      sort: 'gmvBought:desc',
      hidden: 'cogs',
    });
    const fixture = await createPage();
    const request = http.expectOne((req) => req.url === '/api/v1/dashboard/assortment');
    expect(request.request.params.get('from')).toBe('2026-12-01');
    expect(request.request.params.get('to')).toBe('2026-12-15');
    expect(request.request.params.get('marketplace')).toBe('ozon');
    expect(request.request.params.get('category')).toBe('Одежда');
    request.flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector<HTMLSelectElement>('.explorer-dataset')?.value).toBe('assortment');
    expect(element.querySelector<HTMLInputElement>('.explorer-search')?.value).toBe('худи');
    expect(element.querySelector<HTMLSelectElement>('.explorer-group')?.value).toBe('category');
    expect(element.querySelector<HTMLSelectElement>('.explorer-density')?.value).toBe('compact');
    expect(element.querySelector('.explorer-scroll')?.getAttribute('data-density')).toBe('compact');
    expect(headerLabels(element).some((label) => label.startsWith('Себестоимость, ₽'))).toBe(false);
    const sortButton = findSortButton(element, 'GMV выкупленный, ₽');
    expect(sortButton.closest('.explorer-header-cell')?.getAttribute('aria-sort')).toBe(
      'descending',
    );
    expect(element.querySelectorAll('.explorer-group-header')).toHaveLength(1);
    expect(element.querySelector('.explorer-group-header')?.textContent).toContain('Одежда');
    expect(element.querySelector('.explorer-row')?.textContent).toContain('Худи');
  });

  it('hides period, marketplace and category controls for the costs dataset', async () => {
    configurePage({ dataset: 'costs', marketplace: 'wb' });
    const fixture = await createPage();
    http.expectOne((request) => request.url === '/api/v1/costs').flush(costsFixture);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.explorer-period-field')).toBeNull();
    expect(element.querySelector('.explorer-marketplace')).toBeNull();
    expect(element.querySelector('.explorer-category')).toBeNull();
    expect(element.querySelector('.explorer-chips')).toBeNull();
    expect(element.querySelector('.explorer-row')?.textContent).toContain('COST-SKU');
  });

  it('shows a costs-specific empty state without period wording', async () => {
    configurePage({ dataset: 'costs' });
    const fixture = await createPage();
    http.expectOne((request) => request.url === '/api/v1/costs').flush([]);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const empty = element.querySelector('.explorer-empty');

    expect(empty?.textContent).toContain('Себестоимость ещё не заполнена');
    expect(empty?.textContent).not.toContain('За выбранный период');
    expect(empty?.querySelector<HTMLAnchorElement>('a')?.getAttribute('href')).toBe('/costs');
  });

  it('rehydrates dataset and filters when route query params change on the same route', async () => {
    configurePage({ dataset: 'sku', search: 'Худи' });
    const fixture = await createPage();
    await loadSummary(fixture);
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector<HTMLInputElement>('.explorer-search')?.value).toBe('Худи');
    expect(element.querySelectorAll('.explorer-row')).toHaveLength(1);

    queryParamMap$!.next(
      convertToParamMap({
        dataset: 'stocks',
        from: '2026-12-01',
        to: '2026-12-15',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const request = http.expectOne((req) => req.url === '/api/v1/dashboard/stocks');
    expect(request.request.params.get('from')).toBe('2026-12-01');
    expect(request.request.params.get('to')).toBe('2026-12-15');
    request.flush(createStocks());
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.querySelector<HTMLSelectElement>('.explorer-dataset')?.value).toBe('stocks');
    expect(element.querySelector<HTMLInputElement>('.explorer-search')?.value).toBe('');
    expect(element.querySelectorAll('.explorer-row')).toHaveLength(1);
    expect(element.querySelector('.explorer-row')?.textContent).toContain('TSH-01');
  });
});
