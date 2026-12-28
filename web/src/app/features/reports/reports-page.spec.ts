import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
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
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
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
    expect(text).toContain('Не удалось сформировать отчёт.');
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

  it('creates a dashboard report with filters and shows type and filters in history', () => {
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

    const inputs = element.querySelectorAll<HTMLInputElement>('.filter-field input');
    expect(inputs).toHaveLength(3);
    inputs[0]!.value = 'Футболки';
    inputs[0]!.dispatchEvent(new Event('input'));
    inputs[1]!.value = 'TSH-BASIC-01';
    inputs[1]!.dispatchEvent(new Event('input'));
    inputs[2]!.value = '701001';
    inputs[2]!.dispatchEvent(new Event('input'));
    fixture.detectChanges();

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
    const inputs = element.querySelectorAll<HTMLInputElement>('.filter-field input');
    expect(inputs).toHaveLength(1);
    inputs[0]!.value = 'Коледино';
    inputs[0]!.dispatchEvent(new Event('input'));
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
});
