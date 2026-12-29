import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptyReviewsResponse,
  createReviewsResponse,
} from '../../../testing/dashboard-fixtures';
import { ReviewsPage } from './reviews-page';

describe('ReviewsPage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(ReviewsPage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/reviews');
  }

  it('loads reviews, questions, themes, samples and exports a report', async () => {
    const fixture = await renderDashboardPage(ReviewsPage);
    expectRequest().flush(createReviewsResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/reviews');

    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(text).toContain('4,25');
    expect(text).toContain('75,00\u00A0%');
    expect(text).toContain('6,50 ч');
    expect(text).toContain('80,00\u00A0%');
    expect(text).toContain('Доставка');
    expect(text).toContain('Негативная');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Доставка задержалась на неделю');
    expect(text).toContain('Нет');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'Отзывы',
      'Негативные',
      'Вопросы',
    ]);
    expectDashboardTableAccessibility(element, 4);

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'reviews',
      marketplace: null,
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      category: null,
      sku: null,
    });
    reportRequest.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(context.navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('filters by category, marketplace and SKU and drills into a SKU', async () => {
    const fixture = await renderDashboardPage(ReviewsPage);
    expectRequest().flush(createReviewsResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const select = element.querySelector<HTMLSelectElement>('.filter-field select')!;
    select.value = 'Футболки';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const categoryRequest = expectRequest();
    expect(categoryRequest.request.params.get('category')).toBe('Футболки');
    categoryRequest.flush(createReviewsResponse({ category: 'Футболки' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const skuButton = element.querySelector<HTMLButtonElement>(
      'button[aria-label="Показать SKU TSH-BASIC-01"]',
    )!;
    skuButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    expect(skuRequest.request.params.get('category')).toBe('Футболки');
    skuRequest.flush(createReviewsResponse({ category: 'Футболки', sku: 'TSH-BASIC-01' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: TSH-BASIC-01');
  });

  it('shows an empty state without themes, samples or charts', async () => {
    const fixture = await renderDashboardPage(ReviewsPage);
    expectRequest().flush(createEmptyReviewsResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Отзывов и вопросов за период нет');
    expect(element.textContent).not.toContain('синка');
    expect(context.createChart).not.toHaveBeenCalled();
    expect(element.querySelector('.dashboard-table')).toBeNull();
  });
});
