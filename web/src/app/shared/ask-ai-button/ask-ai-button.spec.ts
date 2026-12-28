import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AI_CONTEXT_MAX_LENGTH, buildAiContext, splitAiContext } from './ai-context';
import { AskAiButton } from './ask-ai-button';

describe('AskAiButton', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [AskAiButton],
      providers: [provideRouter([])],
    });
  });

  it('links to the AI chat with only the screen context by default', () => {
    const fixture = TestBed.createComponent(AskAiButton);
    fixture.componentRef.setInput('context', 'summary');
    fixture.detectChanges();

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.ask-ai-button',
    );
    expect(link?.textContent?.trim()).toBe('Спросить ИИ');
    expect(link?.getAttribute('aria-label')).toBe('Спросить ИИ по данным экрана');
    const url = new URL(link?.getAttribute('href') ?? '', 'https://test.local');
    expect(url.pathname).toBe('/ai');
    expect(url.searchParams.get('context')).toBe('summary');
    expect(url.searchParams.has('from')).toBe(false);
    expect(url.searchParams.has('to')).toBe(false);
    expect(url.searchParams.has('marketplace')).toBe(false);
  });

  it('passes the period and marketplace when they are present', () => {
    const fixture = TestBed.createComponent(AskAiButton);
    fixture.componentRef.setInput('context', 'dashboards/stocks');
    fixture.componentRef.setInput('from', '2026-12-01');
    fixture.componentRef.setInput('to', '2026-12-07');
    fixture.componentRef.setInput('marketplace', 'ozon');
    fixture.detectChanges();

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.ask-ai-button',
    );
    const url = new URL(link?.getAttribute('href') ?? '', 'https://test.local');
    expect(url.pathname).toBe('/ai');
    expect(url.searchParams.get('context')).toBe('dashboards/stocks');
    expect(url.searchParams.get('from')).toBe('2026-12-01');
    expect(url.searchParams.get('to')).toBe('2026-12-07');
    expect(url.searchParams.get('marketplace')).toBe('ozon');
  });

  it('omits empty optional values', () => {
    const fixture = TestBed.createComponent(AskAiButton);
    fixture.componentRef.setInput('context', 'reports');
    fixture.componentRef.setInput('from', null);
    fixture.componentRef.setInput('to', null);
    fixture.componentRef.setInput('marketplace', null);
    fixture.componentRef.setInput('category', '');
    fixture.componentRef.setInput('sku', '  ');
    fixture.componentRef.setInput('warehouse', null);
    fixture.componentRef.setInput('campaign', null);
    fixture.detectChanges();

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.ask-ai-button',
    );
    const url = new URL(link?.getAttribute('href') ?? '', 'https://test.local');
    expect(Array.from(url.searchParams.keys())).toEqual(['context']);
    expect(url.searchParams.get('context')).toBe('reports');
  });

  it('appends active filters to the bounded context string', () => {
    const fixture = TestBed.createComponent(AskAiButton);
    fixture.componentRef.setInput('context', 'dashboards/ads');
    fixture.componentRef.setInput('category', 'Футболки');
    fixture.componentRef.setInput('sku', 'TSH-1');
    fixture.componentRef.setInput('warehouse', 'FBO');
    fixture.componentRef.setInput('campaign', 'C1');
    fixture.detectChanges();

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.ask-ai-button',
    );
    const url = new URL(link?.getAttribute('href') ?? '', 'https://test.local');
    const context = url.searchParams.get('context') ?? '';
    expect(context.length).toBeLessThanOrEqual(AI_CONTEXT_MAX_LENGTH);
    expect(context).toBe('dashboards/ads; кат=Футболки; SKU=TSH-1; скл=FBO; камп=C1');
    expect(splitAiContext(context)).toEqual({
      base: 'dashboards/ads',
      filters: [
        { label: 'категория', value: 'Футболки' },
        { label: 'SKU', value: 'TSH-1' },
        { label: 'склад', value: 'FBO' },
        { label: 'кампания', value: 'C1' },
      ],
    });
  });
});

describe('AI context helpers', () => {
  it('keeps the base context intact and truncates long filters within 64 characters', () => {
    const context = buildAiContext('dashboards/finance', {
      category: 'Очень длинная категория товаров для проверки ограничения',
      sku: 'VERY-LONG-SKU-IDENTIFIER-1234567890',
      warehouse: 'Коледино',
      campaign: 'campaign',
    });

    expect(context.length).toBeLessThanOrEqual(AI_CONTEXT_MAX_LENGTH);
    expect(context.startsWith('dashboards/finance; кат=')).toBe(true);
    expect(context.endsWith('…')).toBe(true);
    expect(splitAiContext(context).base).toBe('dashboards/finance');
  });

  it('strips control characters and returns an empty context for blank input', () => {
    expect(buildAiContext('  summary  ')).toBe('summary');
    expect(buildAiContext('   ')).toBe('');
    expect(buildAiContext('dashboards/stocks', { sku: 'A\u0000B' })).toBe(
      'dashboards/stocks; SKU=A B',
    );
    expect(splitAiContext('  ')).toEqual({ base: null, filters: [] });
  });

  it('parses legacy colon-separated filter labels', () => {
    expect(splitAiContext('dashboards/finance; категория: Футболки; склад: Коледино')).toEqual({
      base: 'dashboards/finance',
      filters: [
        { label: 'категория', value: 'Футболки' },
        { label: 'склад', value: 'Коледино' },
      ],
    });
  });
});
