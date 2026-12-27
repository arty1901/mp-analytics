import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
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
    fixture.detectChanges();

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.ask-ai-button',
    );
    const url = new URL(link?.getAttribute('href') ?? '', 'https://test.local');
    expect(Array.from(url.searchParams.keys())).toEqual(['context']);
  });
});
