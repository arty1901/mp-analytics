import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import type { AskAiResponse } from '../../core/api/api.models';
import { AiChatPage, aiContextLabel } from './ai-chat-page';

function createAnswer(overrides: Partial<AskAiResponse> = {}): AskAiResponse {
  return {
    answer: 'Выручка снизилась на 12%. Основная причина — падение продаж топ-SKU.',
    table: {
      title: 'Топ SKU по марже',
      columns: [
        { key: 'sku', label: 'SKU', format: 'text' },
        { key: 'margin', label: 'Маржа', format: 'percent' },
      ],
      rows: [{ sku: 'TSH-01', margin: '42,00%' }],
    },
    tools: ['get_sales_by_sku'],
    usage: {
      promptTokens: 100,
      completionTokens: 20,
      totalTokens: 120,
      questionsToday: 3,
      dailyLimit: 50,
    },
    cached: false,
    fallback: false,
    from: '2026-12-21',
    to: '2026-12-27',
    marketplace: null,
    generatedAt: '2026-12-27T10:00:00Z',
    ...overrides,
  };
}

describe('AiChatPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: 'ai', component: AiChatPage }]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function openPage(url = '/ai'): Promise<{
    harness: RouterTestingHarness;
    element: HTMLElement;
  }> {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement! };
  }

  function typeQuestion(
    harness: RouterTestingHarness,
    element: HTMLElement,
    question: string,
  ): HTMLTextAreaElement {
    const input = element.querySelector<HTMLTextAreaElement>('textarea.ai-input')!;
    input.value = question;
    input.dispatchEvent(new Event('input'));
    harness.detectChanges();
    return input;
  }

  function submitForm(harness: RouterTestingHarness, element: HTMLElement): void {
    element
      .querySelector('form.ai-form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    harness.detectChanges();
  }

  it('shows welcome suggestions and sends the screen context with the question', async () => {
    const { harness, element } = await openPage(
      '/ai?context=dashboards%2Fassortment&from=2026-12-01&to=2026-12-07&marketplace=wb',
    );

    expect(element.querySelector('.ai-context-badge')?.textContent).toContain(
      'Контекст: Ассортимент',
    );
    const suggestions = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.ai-suggestion'),
    ).map((button) => button.textContent?.trim());
    expect(suggestions).toEqual([
      'Почему изменилась выручка?',
      'Топ-10 SKU по марже',
      'Что с остатками и OOS?',
      'Оцените эффективность рекламы',
    ]);

    element.querySelector<HTMLButtonElement>('.ai-suggestion')!.click();
    harness.detectChanges();

    const request = http.expectOne('/api/v1/ai/ask');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      question: 'Почему изменилась выручка?',
      context: 'dashboards/assortment',
      from: '2026-12-01',
      to: '2026-12-07',
      marketplace: 'wb',
    });
    expect(element.querySelector('.ai-loading')?.textContent).toContain('ИИ анализирует данные');
    expect(element.querySelector<HTMLTextAreaElement>('textarea.ai-input')?.disabled).toBe(true);
    expect(element.querySelector<HTMLButtonElement>('.ai-send')?.disabled).toBe(true);

    request.flush(createAnswer());
    harness.detectChanges();

    expect(element.querySelector('.ai-message-user')?.textContent).toContain(
      'Почему изменилась выручка?',
    );
    expect(element.querySelector('.ai-message-assistant')?.textContent).toContain(
      'Выручка снизилась на 12%.',
    );
    const region = element.querySelector<HTMLElement>('.ai-table-scroll');
    expect(region?.getAttribute('tabindex')).toBe('0');
    expect(region?.getAttribute('role')).toBe('region');
    expect(region?.getAttribute('aria-label')).toBe('Таблица ответа: Топ SKU по марже');
    expect(element.querySelector('.ai-table caption')?.textContent).toContain('Топ SKU по марже');
    expect(
      Array.from(element.querySelectorAll('.ai-table th')).map((th) => th.textContent),
    ).toEqual(['SKU', 'Маржа']);
    const cells = element.querySelectorAll<HTMLTableCellElement>('.ai-table td');
    expect(cells[0]?.textContent).toContain('TSH-01');
    expect(cells[0]?.classList.contains('ai-cell-numeric')).toBe(false);
    expect(cells[1]?.textContent).toContain('42,00%');
    expect(cells[1]?.classList.contains('ai-cell-numeric')).toBe(true);
    const meta = element.querySelector('.ai-message-meta')?.textContent ?? '';
    expect(meta).toContain('Инструменты: get_sales_by_sku');
    expect(meta).toContain('Осталось вопросов сегодня: 47 из 50');
    expect(meta).toContain('Период: 21.12.2026 – 27.12.2026');
    expect(element.querySelectorAll('.ai-meta-badge')).toHaveLength(0);
    expect(element.querySelector('.ai-loading')).toBeNull();
  });

  it('sends on Enter, keeps Shift+Enter for a new line and omits empty context', async () => {
    const { harness, element } = await openPage();
    expect(element.querySelector('.ai-context-badge')).toBeNull();
    const input = typeQuestion(harness, element, 'Топ-10 SKU по марже');

    input.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', shiftKey: true, bubbles: true }),
    );
    harness.detectChanges();
    http.expectNone('/api/v1/ai/ask');

    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    harness.detectChanges();

    const request = http.expectOne('/api/v1/ai/ask');
    expect(request.request.body).toEqual({ question: 'Топ-10 SKU по марже' });
    request.flush(
      createAnswer({
        table: null,
        cached: true,
        fallback: true,
        tools: [],
      }),
    );
    harness.detectChanges();

    expect(element.querySelector('.ai-message-meta')?.textContent).toContain('Из кэша');
    expect(element.querySelector('.ai-message-meta')?.textContent).toContain('Резервный ответ');
    expect(element.querySelector('.ai-table')).toBeNull();
    expect(element.querySelector<HTMLTextAreaElement>('textarea.ai-input')?.value).toBe('');
  });

  it('shows a ProblemDetails error and retries the same question without duplicating it', async () => {
    const { harness, element } = await openPage();
    typeQuestion(harness, element, 'Почему изменилась выручка?');
    submitForm(harness, element);

    http
      .expectOne('/api/v1/ai/ask')
      .flush(
        { title: 'Дневной лимит вопросов ИИ исчерпан' },
        { status: 429, statusText: 'Too Many Requests' },
      );
    harness.detectChanges();

    const alert = element.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('Дневной лимит вопросов ИИ исчерпан');
    expect(element.querySelectorAll('.ai-message-user')).toHaveLength(1);
    expect(element.querySelectorAll('.ai-message-assistant')).toHaveLength(0);

    (element.querySelector('.ai-error button') as HTMLButtonElement).click();
    harness.detectChanges();

    const retry = http.expectOne('/api/v1/ai/ask');
    expect(retry.request.body).toEqual({ question: 'Почему изменилась выручка?' });
    expect(element.querySelectorAll('.ai-message-user')).toHaveLength(1);
    retry.flush(createAnswer());
    harness.detectChanges();

    expect(element.querySelector('.ai-error')).toBeNull();
    expect(element.querySelectorAll('.ai-message-user')).toHaveLength(1);
    expect(element.querySelectorAll('.ai-message-assistant')).toHaveLength(1);
    expect(element.querySelector('.ai-message-assistant')?.textContent).toContain(
      'Выручка снизилась на 12%.',
    );
  });

  it('ignores a second submit while a request is in flight', async () => {
    const { harness, element } = await openPage();
    typeQuestion(harness, element, 'Что с остатками и OOS?');
    submitForm(harness, element);

    const request = http.expectOne('/api/v1/ai/ask');
    expect(element.querySelector<HTMLButtonElement>('.ai-send')?.disabled).toBe(true);

    submitForm(harness, element);
    element
      .querySelector('textarea.ai-input')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    harness.detectChanges();
    http.expectNone('/api/v1/ai/ask');

    request.flush(createAnswer({ table: null }));
    harness.detectChanges();
    expect(element.querySelector<HTMLButtonElement>('.ai-send')?.disabled).toBe(true);

    typeQuestion(harness, element, 'Вторая строка');
    expect(element.querySelector<HTMLButtonElement>('.ai-send')?.disabled).toBe(false);
  });

  it('keeps the session message history for consecutive questions', async () => {
    const { harness, element } = await openPage();
    typeQuestion(harness, element, 'Почему изменилась выручка?');
    submitForm(harness, element);
    http.expectOne('/api/v1/ai/ask').flush(createAnswer({ answer: 'Первый ответ', table: null }));
    harness.detectChanges();

    typeQuestion(harness, element, 'Что с остатками и OOS?');
    submitForm(harness, element);
    const second = http.expectOne('/api/v1/ai/ask');
    expect(second.request.body).toEqual({ question: 'Что с остатками и OOS?' });
    second.flush(createAnswer({ answer: 'Второй ответ', table: null, tools: [] }));
    harness.detectChanges();

    expect(element.querySelectorAll('.ai-message-user')).toHaveLength(2);
    expect(element.querySelectorAll('.ai-message-assistant')).toHaveLength(2);
    const text = element.textContent ?? '';
    expect(text).toContain('Первый ответ');
    expect(text).toContain('Второй ответ');
  });

  it('cancels an in-flight request when the page is destroyed', async () => {
    const { harness, element } = await openPage();
    typeQuestion(harness, element, 'Оцените эффективность рекламы');
    submitForm(harness, element);

    const request = http.expectOne('/api/v1/ai/ask');
    harness.fixture.destroy();
    expect(request.cancelled).toBe(true);
  });

  it('sends filter-enriched context and shows filters in the context badge', async () => {
    const context = 'dashboards/finance; кат=Футболки; SKU=TSH-BASIC-01; скл=Коледино';
    const { harness, element } = await openPage(`/ai?context=${encodeURIComponent(context)}`);

    expect(element.querySelector('.ai-context-badge')?.textContent).toContain(
      'Контекст: Финансы · категория: Футболки · SKU: TSH-BASIC-01 · склад: Коледино',
    );

    typeQuestion(harness, element, 'Почему упала прибыль?');
    submitForm(harness, element);

    const request = http.expectOne('/api/v1/ai/ask');
    expect(request.request.body).toEqual({
      question: 'Почему упала прибыль?',
      context,
    });
    request.flush(createAnswer());
    harness.detectChanges();
  });

  it('maps screen contexts to readable labels', () => {
    expect(aiContextLabel('summary')).toBe('Обзор');
    expect(aiContextLabel('dashboards')).toBe('Аналитика');
    expect(aiContextLabel('dashboards/assortment')).toBe('Ассортимент');
    expect(aiContextLabel('dashboards/stocks')).toBe('Стоки и OOS');
    expect(aiContextLabel('dashboards/ads')).toBe('Реклама');
    expect(aiContextLabel('dashboards/funnel')).toBe('Воронка продаж');
    expect(aiContextLabel('dashboards/reviews')).toBe('Отзывы и вопросы');
    expect(aiContextLabel('dashboards/search')).toBe('Поиск и позиции');
    expect(aiContextLabel('dashboards/finance')).toBe('Финансы');
    expect(aiContextLabel('dashboards/supplies')).toBe('Поставки');
    expect(aiContextLabel('dashboards/prices')).toBe('Цены и конкуренты');
    expect(aiContextLabel('dashboards/finance; категория: Футболки')).toBe('Финансы');
    expect(aiContextLabel('reports')).toBe('Отчёты');
    expect(aiContextLabel('custom')).toBe('custom');
    expect(aiContextLabel('  ')).toBeNull();
  });
});
