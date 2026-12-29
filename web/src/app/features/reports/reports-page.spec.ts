import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import type { ReportJobResponse } from '../../core/api/api.models';
import '../../core/telegram/telegram-web-app';
import { periodForPreset } from '../../shared/format/period';
import { ReportsPage } from './reports-page';

function report(overrides: Partial<ReportJobResponse> = {}): ReportJobResponse {
  return {
    id: 'report-1',
    type: 'summary',
    marketplace: null,
    periodFrom: '2026-12-01',
    periodTo: '2026-12-07',
    status: 'succeeded',
    fileName: 'report-summary-2026-12-01_2026-12-07.xlsx',
    sizeBytes: 2048,
    downloadUrl: null,
    error: null,
    requestedBy: 'user-1',
    createdAt: '2026-12-27T10:00:00Z',
    startedAt: '2026-12-27T10:00:01Z',
    completedAt: '2026-12-27T10:00:02Z',
    expiresAt: '2027-01-26T10:00:02Z',
    deliveredAt: null,
    deliveryError: null,
    category: null,
    sku: null,
    warehouse: null,
    campaign: null,
    ...overrides,
  };
}

describe('ReportsPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [ReportsPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: 'reports', component: ReportsPage }]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    delete window.Telegram;
    http.verify();
  });

  function expectList(): ReturnType<HttpTestingController['expectOne']> {
    return http.expectOne('/api/v1/reports');
  }

  it('loads report history and requests a download link from the detail endpoint', () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();

    expectList().flush([
      report({ deliveredAt: '2026-12-27T10:00:03Z' }),
      report({ id: 'report-2', status: 'queued', downloadUrl: null, fileName: null }),
      report({
        id: 'report-3',
        status: 'failed',
        downloadUrl: null,
        error: 'Не удалось сформировать отчёт.',
      }),
    ]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );
    const expectedPeriod = periodForPreset(30);

    expect(askUrl.pathname).toBe('/ai');
    expect(askUrl.searchParams.get('context')).toBe('reports');
    expect(askUrl.searchParams.get('from')).toBe(expectedPeriod.from);
    expect(askUrl.searchParams.get('to')).toBe(expectedPeriod.to);
    expect(askUrl.searchParams.has('marketplace')).toBe(false);
    expect(text).toContain('Готов');
    expect(text).toContain('В очереди');
    expect(text).toContain('Ошибка');
    expect(text).toContain('report-summary-2026-12-01_2026-12-07.xlsx');
    expect(text).toContain('2,0 КБ');
    expect(text).toContain('Доставлен в чат');
    expect(text).toContain('Ошибка формирования: Не удалось сформировать отчёт.');
    expect(text).toContain('В чат Telegram отправляются только отчёты');
    expect(
      Array.from(element.querySelectorAll<HTMLOptionElement>('.report-type-select option')).map(
        (option) => option.textContent?.trim(),
      ),
    ).toContain('Обзор');
    expect(text).toContain('Ссылка на файл действует до 26.01.2027');
    expect(element.querySelector('.report-list')?.getAttribute('aria-live')).toBe('polite');

    const downloadButtons = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.report-card button'),
    ).filter((button) => button.textContent?.includes('Скачать'));
    expect(downloadButtons).toHaveLength(1);

    downloadButtons[0]!.click();
    const detailRequest = http.expectOne('/api/v1/reports/report-1');
    expect(detailRequest.request.method).toBe('GET');
    detailRequest.flush(
      report({
        deliveredAt: '2026-12-27T10:00:03Z',
        downloadUrl: 'https://storage.test/reports/report-1.xlsx',
      }),
    );
    expect(open).toHaveBeenCalledWith(
      'https://storage.test/reports/report-1.xlsx',
      '_blank',
      'noopener,noreferrer',
    );
  });

  it('opens a report link through Telegram WebApp inside the Mini App', () => {
    const openLink = vi.fn();
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
        openLink,
      },
    };
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report()]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    (element.querySelector('.report-card button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports/report-1')
      .flush(report({ downloadUrl: 'https://storage.test/reports/report-1.xlsx' }));

    expect(openLink).toHaveBeenCalledWith('https://storage.test/reports/report-1.xlsx');
    expect(open).not.toHaveBeenCalled();
  });

  it('offers a manual link when the browser blocks opening a report link', () => {
    vi.spyOn(window, 'open').mockReturnValue(null);
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report()]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    (element.querySelector('.report-card button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports/report-1')
      .flush(report({ downloadUrl: 'https://storage.test/reports/report-1.xlsx' }));
    fixture.detectChanges();

    const manualLink = element.querySelector<HTMLAnchorElement>('.report-manual-download');
    expect(manualLink?.getAttribute('href')).toBe('https://storage.test/reports/report-1.xlsx');
    expect(element.textContent).toContain('Браузер заблокировал открытие файла');
  });

  it('rejects non-http download links', () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report()]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    (element.querySelector('.report-card button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports/report-1')
      .flush(report({ downloadUrl: 'javascript:alert(1)' }));
    fixture.detectChanges();

    expect(open).not.toHaveBeenCalled();
    expect(element.textContent).toContain('Некорректная ссылка на файл');
  });

  it('shows download errors when a report link cannot be loaded', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report({ downloadUrl: null })]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    (element.querySelector('.report-card button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports/report-1')
      .flush({ title: 'Отчёт не найден' }, { status: 404, statusText: 'Not Found' });
    fixture.detectChanges();

    expect(element.textContent).toContain('Отчёт не найден');
  });

  it('creates a report with selected filters and reloads the list', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const expectedPeriod = periodForPreset(30);
    expectList().flush([]);
    fixture.detectChanges();

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[2]!.click();
    fixture.detectChanges();
    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();

    const createRequest = http.expectOne('/api/v1/reports');
    expect(createRequest.request.method).toBe('POST');
    expect(createRequest.request.body).toEqual({
      type: 'summary',
      marketplace: 'ozon',
      dateFrom: expectedPeriod.from,
      dateTo: expectedPeriod.to,
    });
    createRequest.flush(report({ status: 'queued', downloadUrl: null, fileName: null }));
    expectList().flush([report({ status: 'queued', downloadUrl: null, fileName: null })]);
    fixture.detectChanges();

    expect(element.textContent).toContain('В очереди');
  });

  it('creates a dashboard report with domain selectors and shows type and filters in history', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const expectedPeriod = periodForPreset(30);
    expectList().flush([]);
    fixture.detectChanges();

    const typeSelect = element.querySelector<HTMLSelectElement>('.report-type-select')!;
    typeSelect.value = 'ads';
    typeSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    const optionsRequest = http.expectOne((request) => request.url === '/api/v1/dashboard/ads');
    expect(optionsRequest.request.params.get('from')).toBe(expectedPeriod.from);
    expect(optionsRequest.request.params.get('to')).toBe(expectedPeriod.to);
    optionsRequest.flush({
      categories: ['Футболки', 'Худи'],
      campaigns: [{ marketplace: 'wb', campaignId: '701001', campaignName: 'Поиск' }],
      bySku: [{ vendorCode: 'TSH-BASIC-01' }],
    });
    fixture.detectChanges();

    const selects = element.querySelectorAll<HTMLSelectElement>('.dashboard-filter-grid select');
    expect(selects).toHaveLength(2);
    expect(Array.from(selects[0]!.options).map((option) => option.value)).toEqual([
      '',
      'Футболки',
      'Худи',
    ]);
    selects[0]!.value = 'Футболки';
    selects[0]!.dispatchEvent(new Event('change'));
    const skuInput = element.querySelector<HTMLInputElement>('.dashboard-filter-grid input')!;
    expect(skuInput.getAttribute('list')).toBe('report-sku-options');
    expect(element.querySelector('#report-sku-options option')?.getAttribute('value')).toBe(
      'TSH-BASIC-01',
    );
    skuInput.value = 'TSH-BASIC-01';
    skuInput.dispatchEvent(new Event('input'));
    selects[1]!.value = '701001';
    selects[1]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );
    expect(askUrl.searchParams.get('context')).toBe(
      'reports; кат=Футболки; SKU=TSH-BASIC-01; камп=701001',
    );

    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();
    const createRequest = http.expectOne('/api/v1/reports');
    expect(createRequest.request.body).toEqual({
      type: 'ads',
      marketplace: null,
      dateFrom: expectedPeriod.from,
      dateTo: expectedPeriod.to,
      category: 'Футболки',
      sku: 'TSH-BASIC-01',
      campaign: '701001',
    });
    createRequest.flush(
      report({ type: 'ads', status: 'queued', downloadUrl: null, fileName: null }),
    );
    expectList().flush([
      report({
        type: 'ads',
        category: 'Футболки',
        sku: 'TSH-BASIC-01',
        campaign: '701001',
      }),
    ]);
    fixture.detectChanges();

    const text = element.textContent ?? '';
    expect(text).toContain('Реклама');
    expect(text).toContain('Категория: Футболки · SKU: TSH-BASIC-01 · Кампания: 701001');
  });

  it('offers all ten report types and sends only warehouse for supplies', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const expectedPeriod = periodForPreset(30);
    expectList().flush([]);
    fixture.detectChanges();

    const typeSelect = element.querySelector<HTMLSelectElement>('.report-type-select')!;
    expect(Array.from(typeSelect.options).map((option) => option.value)).toEqual([
      'summary',
      'assortment',
      'stocks',
      'ads',
      'funnel',
      'reviews',
      'search',
      'finance',
      'supplies',
      'prices',
    ]);

    typeSelect.value = 'supplies';
    typeSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    http
      .expectOne((request) => request.url === '/api/v1/dashboard/stocks')
      .flush({
        categories: [],
        warehouses: ['Коледино', 'Хоругвино'],
        bySku: [],
      });
    fixture.detectChanges();
    expect(element.querySelectorAll<HTMLInputElement>('.dashboard-filter-grid input')).toHaveLength(
      0,
    );
    const warehouseSelect = element.querySelector<HTMLSelectElement>('.report-warehouse-select')!;
    expect(Array.from(warehouseSelect.options).map((option) => option.value)).toEqual([
      '',
      'Коледино',
      'Хоругвино',
    ]);
    warehouseSelect.value = 'Коледино';
    warehouseSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();
    const createRequest = http.expectOne('/api/v1/reports');
    expect(createRequest.request.body).toEqual({
      type: 'supplies',
      marketplace: null,
      dateFrom: expectedPeriod.from,
      dateTo: expectedPeriod.to,
      warehouse: 'Коледино',
    });
    createRequest.flush(
      report({
        type: 'supplies',
        warehouse: 'Коледино',
        status: 'queued',
        downloadUrl: null,
        fileName: null,
      }),
    );
    expectList().flush([
      report({
        type: 'supplies',
        warehouse: 'Коледино',
        status: 'queued',
        downloadUrl: null,
        fileName: null,
      }),
    ]);
    fixture.detectChanges();
    expect(element.textContent).toContain('Поставки');
    expect(element.textContent).toContain('Склад: Коледино');
  });

  it('restores filters and period from deep-link query params and persists changes to the URL', async () => {
    const period = periodForPreset(7);
    const harness = await RouterTestingHarness.create(
      `/reports?from=${period.from}&to=${period.to}&type=ads&marketplace=wb&category=${encodeURIComponent('Футболки')}&sku=TSH-BASIC-01&campaign=701001`,
    );
    const element = harness.routeNativeElement!;
    expectList().flush([]);
    const optionsRequest = http.expectOne((request) => request.url === '/api/v1/dashboard/ads');
    expect(optionsRequest.request.params.get('from')).toBe(period.from);
    expect(optionsRequest.request.params.get('marketplace')).toBe('wb');
    optionsRequest.flush({
      categories: ['Футболки', 'Худи'],
      campaigns: [{ marketplace: 'wb', campaignId: '701001', campaignName: 'Поиск' }],
      bySku: [{ vendorCode: 'TSH-BASIC-01' }],
    });
    harness.detectChanges();

    expect(element.querySelector<HTMLSelectElement>('.report-type-select')?.value).toBe('ads');
    expect(element.querySelector<HTMLSelectElement>('.report-category-select')?.value).toBe(
      'Футболки',
    );
    expect(element.querySelector<HTMLSelectElement>('.report-campaign-select')?.value).toBe(
      '701001',
    );
    expect(element.querySelector<HTMLInputElement>('.dashboard-filter-grid input')?.value).toBe(
      'TSH-BASIC-01',
    );
    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    expect(toggles[1]?.getAttribute('aria-checked')).toBe('true');

    const categorySelect = element.querySelector<HTMLSelectElement>('.report-category-select')!;
    categorySelect.value = 'Худи';
    categorySelect.dispatchEvent(new Event('change'));
    harness.detectChanges();

    const searchParams = new URLSearchParams(TestBed.inject(Location).path().split('?')[1] ?? '');
    expect(searchParams.get('from')).toBe(period.from);
    expect(searchParams.get('to')).toBe(period.to);
    expect(searchParams.get('type')).toBe('ads');
    expect(searchParams.get('marketplace')).toBe('wb');
    expect(searchParams.get('category')).toBe('Худи');
    expect(searchParams.get('sku')).toBe('TSH-BASIC-01');
    expect(searchParams.get('campaign')).toBe('701001');

    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();
    const createRequest = http.expectOne('/api/v1/reports');
    expect(createRequest.request.body).toEqual({
      type: 'ads',
      marketplace: 'wb',
      dateFrom: period.from,
      dateTo: period.to,
      category: 'Худи',
      sku: 'TSH-BASIC-01',
      campaign: '701001',
    });
    createRequest.flush(report({ status: 'queued', downloadUrl: null, fileName: null }));
    expectList().flush([]);
    harness.fixture.destroy();
  });

  it('ignores a second create click while the request is in flight', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const createButton = element.querySelector<HTMLButtonElement>(
      '.report-form mat-card-actions button',
    )!;

    createButton.click();
    fixture.detectChanges();
    expect(createButton.disabled).toBe(true);
    const requests = http.match('/api/v1/reports');
    expect(requests).toHaveLength(1);
    createButton.click();
    fixture.detectChanges();
    http.expectNone('/api/v1/reports');

    requests[0]!.flush(report({ status: 'queued', downloadUrl: null, fileName: null }));
    expectList().flush([]);
  });

  it('blocks creation for an invalid period and shows create errors', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const inputs = element.querySelectorAll<HTMLInputElement>('input[type="date"]');
    inputs[0]!.value = '2099-01-01';
    inputs[0]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Дата начала должна быть не позже даты окончания');
    http.expectNone('/api/v1/reports');

    inputs[0]!.value = '2026-12-01';
    inputs[0]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    (element.querySelector('.report-form mat-card-actions button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports')
      .flush({ title: 'Очередь недоступна' }, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    expect(element.textContent).toContain('Очередь недоступна');
  });

  it('polls while reports are active and stops when they finish', async () => {
    vi.useFakeTimers();
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report({ status: 'queued', downloadUrl: null, fileName: null })]);
    fixture.detectChanges();

    await vi.advanceTimersByTimeAsync(1500);
    expectList().flush([report({ status: 'succeeded' })]);
    fixture.detectChanges();

    await vi.advanceTimersByTimeAsync(3000);
    http.expectNone('/api/v1/reports');
    fixture.destroy();
  });

  it('clears the polling timer on destroy', async () => {
    vi.useFakeTimers();
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report({ status: 'running', downloadUrl: null })]);
    fixture.detectChanges();

    fixture.destroy();
    await vi.advanceTimersByTimeAsync(3000);
    http.expectNone('/api/v1/reports');
  });

  it('does not apply an in-flight response or restart polling after destroy', async () => {
    vi.useFakeTimers();
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    const request = expectList();

    fixture.destroy();
    expect(request.cancelled).toBe(true);
    await vi.advanceTimersByTimeAsync(3000);

    http.expectNone('/api/v1/reports');
  });

  it('shows busy state while downloading and ignores a second click', () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([report({ downloadUrl: null })]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const button = element.querySelector<HTMLButtonElement>('.report-card button')!;

    button.click();
    fixture.detectChanges();
    const detailRequests = http.match('/api/v1/reports/report-1');
    expect(detailRequests).toHaveLength(1);
    expect(button.disabled).toBe(true);
    expect(button.textContent).toContain('Получаем ссылку');
    button.click();
    http.expectNone('/api/v1/reports/report-1');

    detailRequests[0]!.flush(report({ downloadUrl: 'https://storage.test/file.xlsx' }));
    fixture.detectChanges();
    expect(open).toHaveBeenCalledTimes(1);
    expect(button.disabled).toBe(false);
  });

  it('shows list errors and retries', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush(
      { title: 'Сервис недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Сервис недоступен');

    (element.querySelector('.report-error-card button') as HTMLButtonElement).click();
    expectList().flush([report()]);
    fixture.detectChanges();
    expect(element.textContent).toContain('report-summary-2026-12-01_2026-12-07.xlsx');
  });

  it('shows an empty state', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([]);
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Отчётов пока нет');
  });

  it('filters report history by search, status and type with a reset state', () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([
      report({ id: 'r1', type: 'summary', requestedBy: 'user-1', status: 'succeeded' }),
      report({
        id: 'r2',
        type: 'ads',
        requestedBy: 'user-2',
        status: 'queued',
        fileName: null,
        downloadUrl: null,
      }),
      report({
        id: 'r3',
        type: 'stocks',
        requestedBy: 'user-3',
        status: 'failed',
        fileName: null,
        downloadUrl: null,
        error: 'Сбой формирования',
      }),
    ]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const cards = () => element.querySelectorAll('.report-card');

    const search = element.querySelector<HTMLInputElement>('.report-history-search')!;
    expect(search).not.toBeNull();
    search.value = 'user-2';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cards()).toHaveLength(1);
    expect(element.querySelector('.report-card')?.textContent).toContain('Реклама');

    search.value = 'report-summary';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cards()).toHaveLength(1);
    expect(element.querySelector('.report-card')?.textContent).toContain('user-1');

    search.value = '';
    search.dispatchEvent(new Event('input'));
    const statusSelect = element.querySelector<HTMLSelectElement>('.report-history-status')!;
    statusSelect.value = 'failed';
    statusSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cards()).toHaveLength(1);
    expect(element.querySelector('.report-card')?.textContent).toContain('Сбой формирования');

    const typeSelect = element.querySelector<HTMLSelectElement>('.report-history-type')!;
    typeSelect.value = 'ads';
    typeSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(cards()).toHaveLength(0);
    expect(element.querySelector('.report-no-results')?.textContent).toContain('Ничего не найдено');

    element.querySelector<HTMLButtonElement>('.report-history-reset')!.click();
    fixture.detectChanges();
    expect(cards()).toHaveLength(3);
    expect(search.value).toBe('');
    expect(statusSelect.value).toBe('');
    expect(typeSelect.value).toBe('');

    search.value = 'Реклама';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(cards()).toHaveLength(1);
    expect(element.querySelector('.report-card')?.textContent).toContain('user-2');
  });

  it('duplicates a report into the form without creating it immediately', async () => {
    const scrollIntoView = vi.fn();
    Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', {
      value: scrollIntoView,
      configurable: true,
    });
    try {
      const fixture = TestBed.createComponent(ReportsPage);
      fixture.detectChanges();
      expectList().flush([
        report({
          id: 'r-ads',
          type: 'ads',
          marketplace: 'ozon',
          periodFrom: '2026-12-01',
          periodTo: '2026-12-15',
          category: 'Футболки',
          sku: 'TSH-BASIC-01',
          campaign: '701001',
        }),
      ]);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      element.querySelector<HTMLButtonElement>('.report-duplicate')!.click();
      fixture.detectChanges();
      await fixture.whenStable();
      const optionsRequest = http.expectOne((request) => request.url === '/api/v1/dashboard/ads');
      expect(optionsRequest.request.params.get('from')).toBe('2026-12-01');
      expect(optionsRequest.request.params.get('to')).toBe('2026-12-15');
      optionsRequest.flush({
        categories: ['Футболки', 'Худи'],
        campaigns: [{ marketplace: 'ozon', campaignId: '701001', campaignName: 'Поиск' }],
        bySku: [{ vendorCode: 'TSH-BASIC-01' }],
      });
      await Promise.resolve();
      fixture.detectChanges();

      expect(element.querySelector<HTMLSelectElement>('.report-type-select')?.value).toBe('ads');
      expect(element.querySelector<HTMLSelectElement>('.report-category-select')?.value).toBe(
        'Футболки',
      );
      expect(element.querySelector<HTMLInputElement>('.dashboard-filter-grid input')?.value).toBe(
        'TSH-BASIC-01',
      );
      expect(element.querySelector<HTMLSelectElement>('.report-campaign-select')?.value).toBe(
        '701001',
      );
      const dates = element.querySelectorAll<HTMLInputElement>('.report-form input[type="date"]');
      expect(dates[0]?.value).toBe('2026-12-01');
      expect(dates[1]?.value).toBe('2026-12-15');
      const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
      expect(toggles[2]?.getAttribute('aria-checked')).toBe('true');
      expect(scrollIntoView).toHaveBeenCalled();
      expect(document.activeElement).toBe(element.querySelector('.report-type-select'));
      http.expectNone((request) => request.method === 'POST' && request.url === '/api/v1/reports');
    } finally {
      Reflect.deleteProperty(HTMLElement.prototype, 'scrollIntoView');
    }
  });

  it('opens report details in a drawer with full metadata', async () => {
    const fixture = TestBed.createComponent(ReportsPage);
    fixture.detectChanges();
    expectList().flush([
      report({
        id: 'r-detail',
        type: 'stocks',
        status: 'failed',
        requestedBy: 'user-7',
        warehouse: 'Коледино',
        fileName: null,
        sizeBytes: null,
        downloadUrl: null,
        error: 'Сбой выгрузки',
      }),
    ]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('.report-details')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const drawer = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(drawer).not.toBeNull();
    const text = drawer.textContent ?? '';
    expect(text).toContain('r-detail');
    expect(text).toContain('Стоки и OOS');
    expect(text).toContain('Ошибка');
    expect(text).toContain('user-7');
    expect(text).toContain('Коледино');
    expect(text).toContain('Сбой выгрузки');
    expect(text).toContain('01.12.2026');
    expect(text).toContain('07.12.2026');
    drawer.querySelector<HTMLButtonElement>('.drawer-close')!.click();
    fixture.detectChanges();
    expect(element.querySelector('[role="dialog"]')).toBeNull();
  });
});
