import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute } from '@angular/router';
import type { Subscription } from 'rxjs';
import type {
  AiColumnFormat,
  AskAiRequest,
  AskAiResponse,
  MarketplaceValue,
} from '../../core/api/api.models';
import { AiApi } from '../../core/api/ai-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { splitAiContext } from '../../shared/ask-ai-button/ai-context';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';

interface ChatMessage {
  id: number;
  role: 'user' | 'assistant';
  text: string;
  answer: AskAiResponse | null;
}

export function aiContextLabel(context: string | null): string | null {
  const { base } = splitAiContext(context);
  if (!base) {
    return null;
  }

  switch (base.toLowerCase()) {
    case 'summary':
      return 'Обзор';
    case 'dashboards':
      return 'Аналитика';
    case 'dashboards/assortment':
    case 'assortment':
      return 'Ассортимент';
    case 'dashboards/stocks':
    case 'stocks':
      return 'Стоки и OOS';
    case 'dashboards/ads':
    case 'ads':
      return 'Реклама';
    case 'dashboards/funnel':
    case 'funnel':
      return 'Воронка продаж';
    case 'dashboards/reviews':
    case 'reviews':
      return 'Отзывы и вопросы';
    case 'dashboards/search':
    case 'search':
      return 'Поиск и позиции';
    case 'dashboards/finance':
    case 'finance':
      return 'Финансы';
    case 'dashboards/supplies':
    case 'supplies':
      return 'Поставки';
    case 'dashboards/prices':
    case 'prices':
      return 'Цены и конкуренты';
    case 'reports':
      return 'Отчёты';
    case 'telegram':
      return 'Telegram';
    default:
      return base;
  }
}

@Component({
  selector: 'app-ai-chat-page',
  imports: [MatButtonModule, MatCardModule, MatProgressSpinnerModule, MskDatePipe],
  templateUrl: './ai-chat-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AiChatPage {
  private readonly aiApi = inject(AiApi);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private activeSubscription: Subscription | null = null;
  private requestSequence = 0;
  private messageSequence = 0;
  private destroyed = false;
  private lastFailedQuestion: string | null = null;

  protected readonly suggestions = [
    'Почему изменилась выручка?',
    'Топ-10 SKU по марже',
    'Что с остатками и OOS?',
    'Оцените эффективность рекламы',
  ];
  protected readonly messages = signal<ChatMessage[]>([]);
  protected readonly draft = signal('');
  protected readonly sending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly context = signal<string | null>(null);
  protected readonly from = signal<string | null>(null);
  protected readonly to = signal<string | null>(null);
  protected readonly marketplace = signal<MarketplaceValue | null>(null);
  protected readonly contextLabel = computed(() => aiContextLabel(this.context()));
  protected readonly contextFilters = computed(() => splitAiContext(this.context()).filters);
  protected readonly contextBadge = computed(() => {
    const label = this.contextLabel();
    if (!label) {
      return null;
    }

    const filters = this.contextFilters();
    if (filters.length === 0) {
      return `Контекст: ${label}`;
    }

    const filterText = filters.map((filter) => `${filter.label}: ${filter.value}`).join(' · ');
    return `Контекст: ${label} · ${filterText}`;
  });

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.context.set(normalizeParam(params.get('context')));
      this.from.set(normalizeParam(params.get('from')));
      this.to.set(normalizeParam(params.get('to')));
      const marketplace = params.get('marketplace');
      this.marketplace.set(marketplace === 'wb' || marketplace === 'ozon' ? marketplace : null);
    });
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.requestSequence++;
      this.activeSubscription?.unsubscribe();
      this.activeSubscription = null;
    });
  }

  protected onDraftInput(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing) {
      return;
    }

    event.preventDefault();
    this.send();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    this.send();
  }

  protected send(): void {
    const question = this.draft().trim();
    if (!question || this.sending()) {
      return;
    }

    this.draft.set('');
    this.sendQuestion(question, true);
  }

  protected askSuggestion(question: string): void {
    if (this.sending()) {
      return;
    }

    this.draft.set('');
    this.sendQuestion(question, true);
  }

  protected retry(): void {
    const question = this.lastFailedQuestion;
    if (!question || this.sending()) {
      return;
    }

    this.sendQuestion(question, false);
  }

  protected remainingFor(answer: AskAiResponse): number {
    return Math.max(0, answer.usage.dailyLimit - answer.usage.questionsToday);
  }

  protected isNumericFormat(format: AiColumnFormat): boolean {
    return format !== 'text' && format !== 'date';
  }

  private sendQuestion(question: string, addUserMessage: boolean): void {
    if (this.sending()) {
      return;
    }

    this.activeSubscription?.unsubscribe();
    const requestId = ++this.requestSequence;
    this.error.set(null);
    this.lastFailedQuestion = question;
    if (addUserMessage) {
      this.messages.update((messages) => [
        ...messages,
        { id: ++this.messageSequence, role: 'user', text: question, answer: null },
      ]);
    }

    const request: AskAiRequest = { question };
    const context = this.context();
    const from = this.from();
    const to = this.to();
    const marketplace = this.marketplace();
    if (context) {
      request.context = context;
    }

    if (from) {
      request.from = from;
    }

    if (to) {
      request.to = to;
    }

    if (marketplace) {
      request.marketplace = marketplace;
    }

    this.sending.set(true);
    this.activeSubscription = this.aiApi.ask(request).subscribe({
      next: (response) => {
        if (this.destroyed || requestId !== this.requestSequence) {
          return;
        }

        this.sending.set(false);
        this.activeSubscription = null;
        this.lastFailedQuestion = null;
        this.messages.update((messages) => [
          ...messages,
          {
            id: ++this.messageSequence,
            role: 'assistant',
            text: response.answer,
            answer: response,
          },
        ]);
      },
      error: (failure: unknown) => {
        if (this.destroyed || requestId !== this.requestSequence) {
          return;
        }

        this.sending.set(false);
        this.activeSubscription = null;
        this.error.set(problemTitle(failure));
      },
    });
  }
}

function normalizeParam(value: string | null): string | null {
  const normalized = value?.trim();
  return normalized ? normalized : null;
}
