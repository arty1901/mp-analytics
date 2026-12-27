import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { AskAiResponse } from './api.models';
import { AiApi } from './ai-api.service';

describe('AiApi', () => {
  let api: AiApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AiApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('posts the question and context to the AI ask endpoint', () => {
    const response: AskAiResponse = {
      answer: 'Выручка выросла на 12%.',
      table: null,
      tools: ['get_kpi'],
      usage: {
        promptTokens: 100,
        completionTokens: 20,
        totalTokens: 120,
        questionsToday: 1,
        dailyLimit: 50,
      },
      cached: false,
      fallback: false,
      from: '2026-12-01',
      to: '2026-12-07',
      marketplace: 'wb',
      generatedAt: '2026-12-07T10:00:00Z',
    };
    let received: AskAiResponse | undefined;
    api
      .ask({
        question: 'Почему выросла выручка?',
        context: 'summary',
        from: '2026-12-01',
        to: '2026-12-07',
        marketplace: 'wb',
      })
      .subscribe((value) => {
        received = value;
      });

    const request = http.expectOne('/api/v1/ai/ask');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      question: 'Почему выросла выручка?',
      context: 'summary',
      from: '2026-12-01',
      to: '2026-12-07',
      marketplace: 'wb',
    });
    request.flush(response);

    expect(received).toEqual(response);
  });

  it('sends only the question when no context is provided', () => {
    api.ask({ question: 'Что с остатками?' }).subscribe();

    const request = http.expectOne('/api/v1/ai/ask');
    expect(request.request.body).toEqual({ question: 'Что с остатками?' });
    request.flush({});
  });
});
