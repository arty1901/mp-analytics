import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import type { CostHistory, CostImport } from '../../core/api/api.models';
import { CostsPage } from './costs-page';

function cost(overrides: Partial<CostHistory> = {}): CostHistory {
  return {
    id: 'cost-1',
    sku: 'TSH-BASIC-01',
    cost: 500,
    packagingCost: 40,
    otherCosts: 10,
    totalUnitCost: 550,
    effectiveFrom: '2026-12-01',
    note: 'manual',
    createdBy: 'user-1',
    createdAt: '2026-12-27T09:00:00Z',
    updatedAt: '2026-12-27T10:00:00Z',
    ...overrides,
  };
}

function costImport(overrides: Partial<CostImport> = {}): CostImport {
  return {
    id: 'import-1',
    fileName: 'costs.csv',
    format: 'csv',
    importedBy: 'user-12345678',
    totalRows: 3,
    createdCount: 2,
    updatedCount: 1,
    failedCount: 0,
    errors: [],
    createdAt: '2026-12-27T10:00:00Z',
    ...overrides,
  };
}

describe('CostsPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CostsPage],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    http.verify();
  });

  function expectCurrent() {
    return http.expectOne((request) => request.url === '/api/v1/costs');
  }

  function expectImports() {
    return http.expectOne(
      (request) => request.url === '/api/v1/costs/imports' && request.params.get('limit') === '20',
    );
  }

  function flushInitial(costs: CostHistory[] = [], imports: CostImport[] = []): void {
    expectCurrent().flush(costs);
    expectImports().flush(imports);
  }

  it('loads current costs, history journal and accessible tables', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([cost()], [costImport()]);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';

    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('500,00\u00A0₽');
    expect(text).toContain('550,00\u00A0₽');
    expect(text).toContain('01.12.2026');
    expect(text).toContain('costs.csv');
    expect(text).toContain('user-123');
    expect(element.querySelector('button[aria-label="Изменить TSH-BASIC-01"]')).not.toBeNull();
    expect(element.querySelector('button[aria-label="История TSH-BASIC-01"]')).not.toBeNull();
    const regions = Array.from(element.querySelectorAll<HTMLElement>('.dashboard-table-scroll'));
    expect(regions).toHaveLength(2);
    for (const region of regions) {
      expect(region.getAttribute('tabindex')).toBe('0');
      expect(region.getAttribute('role')).toBe('region');
      expect(region.getAttribute('aria-label')).toBeTruthy();
    }
    expect(element.querySelectorAll('.dashboard-table caption')).toHaveLength(2);
  });

  it('keeps the import help visible independently from table scroll hints', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const importCard = element.querySelector<HTMLElement>('.costs-import-card')!;
    const help = importCard.querySelector<HTMLElement>('.costs-import-hint');

    expect(help?.textContent).toContain(
      'Поддерживаются XLSX, CSV и 1С-файлы с разделителями «;», «,» или табуляцией.',
    );
    expect(importCard.querySelector('.dashboard-table-hint')).toBeNull();
  });

  it('validates manual input, edits a row and saves the cost', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([cost()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (
      element.querySelector('.costs-manual-card mat-card-actions button') as HTMLButtonElement
    ).click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Укажите SKU');
    http.expectNone('/api/v1/costs/TSH-BASIC-01');

    (
      element.querySelector('button[aria-label="Изменить TSH-BASIC-01"]') as HTMLButtonElement
    ).click();
    fixture.detectChanges();
    const skuInput = element.querySelector<HTMLInputElement>('input[name="costSku"]')!;
    const costInput = element.querySelector<HTMLInputElement>('input[name="costValue"]')!;
    expect(skuInput.value).toBe('TSH-BASIC-01');
    expect(costInput.value).toBe('500');
    costInput.value = '600.5';
    costInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const saveButton = element.querySelector<HTMLButtonElement>(
      '.costs-manual-card mat-card-actions button',
    )!;
    saveButton.click();
    const saveRequest = http.expectOne('/api/v1/costs/TSH-BASIC-01');
    expect(saveRequest.request.method).toBe('PUT');
    expect(saveRequest.request.body).toEqual({
      cost: 600.5,
      packagingCost: 40,
      otherCosts: 10,
      effectiveFrom: '2026-12-01',
      note: 'manual',
    });
    saveRequest.flush(cost({ cost: 600.5, totalUnitCost: 650.5 }));
    expectCurrent().flush([cost({ cost: 600.5, totalUnitCost: 650.5 })]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Себестоимость сохранена');
    expect(element.textContent).toContain('600,50\u00A0₽');
  });

  it('scrolls the edit form into view when editing a cost', async () => {
    const originalScroll = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'scrollIntoView');
    const scrollIntoView = vi.fn();
    Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', {
      configurable: true,
      writable: true,
      value: scrollIntoView,
    });
    try {
      const fixture = TestBed.createComponent(CostsPage);
      fixture.detectChanges();
      flushInitial([cost()], []);
      fixture.detectChanges();
      await fixture.whenStable();
      const element = fixture.nativeElement as HTMLElement;

      (
        element.querySelector('button[aria-label="Изменить TSH-BASIC-01"]') as HTMLButtonElement
      ).click();

      expect(scrollIntoView).toHaveBeenCalledWith({ block: 'start' });
    } finally {
      if (originalScroll) {
        Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', originalScroll);
      } else {
        delete (HTMLElement.prototype as Partial<HTMLElement>).scrollIntoView;
      }
    }
  });

  it('moves focus to the form on edit and links validation errors to fields', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([cost()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (
      element.querySelector('button[aria-label="Изменить TSH-BASIC-01"]') as HTMLButtonElement
    ).click();
    fixture.detectChanges();
    const skuInput = element.querySelector<HTMLInputElement>('input[name="costSku"]')!;
    expect(document.activeElement).toBe(skuInput);

    skuInput.value = '';
    skuInput.dispatchEvent(new Event('input'));
    const costInput = element.querySelector<HTMLInputElement>('input[name="costValue"]')!;
    costInput.value = '-1';
    costInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    (
      element.querySelector('.costs-manual-card mat-card-actions button') as HTMLButtonElement
    ).click();
    fixture.detectChanges();

    expect(skuInput.getAttribute('aria-invalid')).toBe('true');
    expect(skuInput.getAttribute('aria-describedby')).toBe('cost-sku-error');
    expect(element.querySelector('#cost-sku-error')?.textContent).toContain('Укажите SKU');
    expect(document.activeElement).toBe(skuInput);
    expect(costInput.getAttribute('aria-invalid')).toBe('true');
    expect(costInput.getAttribute('aria-describedby')).toBe('cost-value-error');
  });

  it('ignores stale SKU history responses that arrive out of order', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([cost()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const historyButton = element.querySelector<HTMLButtonElement>(
      'button[aria-label="История TSH-BASIC-01"]',
    )!;

    historyButton.click();
    historyButton.click();
    const requests = http.match('/api/v1/costs/TSH-BASIC-01');
    expect(requests).toHaveLength(2);

    requests[1]!.flush({
      sku: 'TSH-BASIC-01',
      current: cost({ cost: 600 }),
      history: [cost({ id: 'new', cost: 600 })],
    });
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('600,00\u00A0₽');

    requests[0]!.flush({
      sku: 'TSH-BASIC-01',
      current: cost({ cost: 400 }),
      history: [cost({ id: 'old', cost: 400 })],
    });
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('600,00\u00A0₽');
    expect(element.textContent).not.toContain('400,00\u00A0₽');
  });

  it('rejects invalid manual amounts and loads SKU history', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([cost()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const skuInput = element.querySelector<HTMLInputElement>('input[name="costSku"]')!;
    const costInput = element.querySelector<HTMLInputElement>('input[name="costValue"]')!;
    skuInput.value = 'TSH-BASIC-01';
    skuInput.dispatchEvent(new Event('input'));
    costInput.value = '12.345';
    costInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    (
      element.querySelector('.costs-manual-card mat-card-actions button') as HTMLButtonElement
    ).click();
    fixture.detectChanges();
    expect(element.textContent).toContain(
      'Суммы не могут быть отрицательными. Укажите не более двух знаков после запятой.',
    );

    (
      element.querySelector('button[aria-label="История TSH-BASIC-01"]') as HTMLButtonElement
    ).click();
    const historyRequest = http.expectOne('/api/v1/costs/TSH-BASIC-01');
    expect(historyRequest.request.method).toBe('GET');
    historyRequest.flush({
      sku: 'TSH-BASIC-01',
      current: cost(),
      history: [cost(), cost({ id: 'cost-0', effectiveFrom: '2026-11-01', cost: 450 })],
    });
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('История SKU TSH-BASIC-01');
    expect(element.textContent).toContain('01.11.2026');
    expect(element.textContent).toContain('450,00\u00A0₽');
    const historyCard = element.querySelector<HTMLElement>('.costs-history-card')!;
    const closeButton = historyCard.querySelector<HTMLButtonElement>('mat-card-actions button')!;
    closeButton.click();
    fixture.detectChanges();
    expect(element.querySelector('.costs-history-card')).toBeNull();
  });

  it('renders a localized file picker wired to the hidden input', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('input[type="file"]')!;
    const picker = element.querySelector<HTMLElement>('.costs-file-picker')!;
    const button = picker.querySelector<HTMLButtonElement>('button')!;

    expect(button.textContent?.trim()).toBe('Выбрать файл');
    expect(picker.textContent).toContain('Файл не выбран');
    expect(input.classList.contains('visually-hidden')).toBe(true);
    expect(input.getAttribute('tabindex')).toBe('-1');

    const clickSpy = vi.spyOn(input, 'click').mockImplementation(() => undefined);
    button.click();
    expect(clickSpy).toHaveBeenCalledTimes(1);

    const file = new File(['sku;cost\nSKU-1;100\n'], 'costs.csv', { type: 'text/csv' });
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(button.textContent?.trim()).toBe('Выбрать другой файл');
    expect(picker.textContent).toContain('Выбран файл: costs.csv');
  });

  it('validates file size, imports a CSV file and shows row errors', async () => {
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    flushInitial([], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('input[type="file"]')!;
    const uploadButton = element.querySelector<HTMLButtonElement>(
      '.costs-import-card mat-card-actions button',
    )!;
    expect(uploadButton.disabled).toBe(true);

    const largeFile = new File(['x'], 'large.csv', { type: 'text/csv' });
    Object.defineProperty(largeFile, 'size', { value: 2 * 1024 * 1024 + 1 });
    Object.defineProperty(input, 'files', { value: [largeFile], configurable: true });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.textContent).toContain('Файл больше 2 МБ');
    expect(uploadButton.disabled).toBe(true);

    const content = 'sku;cost\nSKU-1;100\nBAD;abc\n';
    const file = new File([content], 'costs.csv', { type: 'text/csv' });
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.textContent).toContain('Выбран файл: costs.csv');
    expect(uploadButton.disabled).toBe(false);

    uploadButton.click();
    let pendingImport: ReturnType<HttpTestingController['expectOne']> | undefined;
    await vi.waitFor(() => {
      pendingImport ??= http.expectOne('/api/v1/costs/import');
    });
    if (!pendingImport) {
      throw new Error('Import request was not sent');
    }

    const importRequest = pendingImport;
    expect(importRequest.request.method).toBe('POST');
    expect(importRequest.request.body).toEqual({
      fileName: 'costs.csv',
      contentBase64: btoa(content),
    });
    importRequest.flush(
      costImport({
        totalRows: 2,
        createdCount: 1,
        updatedCount: 0,
        failedCount: 1,
        errors: [{ rowNumber: 3, sku: 'BAD', message: 'Некорректная сумма' }],
      }),
    );
    fixture.detectChanges();
    expectCurrent().flush([]);
    expectImports().flush([]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Импорт завершён: добавлено 1, обновлено 0, ошибок 1');
    expect(element.textContent).toContain('Некорректная сумма');
    expect(element.textContent).toContain('BAD');
    expect(element.textContent).not.toContain('Выбран файл:');
  });

  it('downloads the XLSX template and retries failed list requests', async () => {
    const createObjectURL = vi.fn(() => 'blob:template');
    const revokeObjectURL = vi.fn();
    Object.defineProperty(URL, 'createObjectURL', {
      value: createObjectURL,
      configurable: true,
    });
    Object.defineProperty(URL, 'revokeObjectURL', {
      value: revokeObjectURL,
      configurable: true,
    });
    const anchorClick = vi
      .spyOn(HTMLAnchorElement.prototype, 'click')
      .mockImplementation(() => undefined);
    const fixture = TestBed.createComponent(CostsPage);
    fixture.detectChanges();
    expectCurrent().flush(
      { title: 'Сервис недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    expectImports().flush(
      { title: 'Журнал недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Сервис недоступен');
    expect(element.textContent).toContain('Журнал недоступен');
    (
      element.querySelector('.costs-import-card mat-card-content button') as HTMLButtonElement
    ).click();
    const templateRequest = http.expectOne('/api/v1/costs/import/template');
    expect(templateRequest.request.responseType).toBe('blob');
    templateRequest.flush(new Blob(['xlsx']));
    fixture.detectChanges();
    expect(createObjectURL).toHaveBeenCalledTimes(1);
    expect(anchorClick).toHaveBeenCalledTimes(1);
    await vi.waitFor(() => expect(revokeObjectURL).toHaveBeenCalledWith('blob:template'));

    const retryButtons = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.costs-page button'),
    ).filter((button) => button.textContent?.trim() === 'Повторить');
    expect(retryButtons).toHaveLength(2);
    retryButtons[0]!.click();
    expectCurrent().flush([]);
    retryButtons[1]!.click();
    expectImports().flush([]);
    fixture.detectChanges();
    expect(element.textContent).toContain('Себестоимость ещё не заполнена');
    expect(element.textContent).toContain('Импортов ещё не было');
  });
});
