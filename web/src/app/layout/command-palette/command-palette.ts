import { A11yModule } from '@angular/cdk/a11y';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { catchError, of } from 'rxjs';
import type { MetricDefinition } from '../../core/api/api.models';
import { MetricsApi } from '../../core/api/metrics-api.service';
import {
  SavedViewsService,
  type SavedViewSection,
} from '../../core/saved-views/saved-views.service';

interface CommandItem {
  id: string;
  label: string;
  subtitle?: string;
  route?: string;
  queryParams?: Record<string, string>;
  keywords: string;
}

interface CommandGroup {
  label: string;
  items: CommandItem[];
}

const SAVED_VIEW_SECTION_LABELS: Record<SavedViewSection, string> = {
  overview: 'Обзор',
  analytics: 'Аналитика',
  explorer: 'Таблицы данных',
};

const NAVIGATION_ITEMS: readonly CommandItem[] = [
  {
    id: 'nav-overview',
    label: 'Обзор',
    subtitle: 'Ключевые показатели и динамика',
    route: '/overview',
    keywords: 'обзор сводка kpi gmv прибыль',
  },
  {
    id: 'nav-analytics',
    label: 'Аналитика',
    subtitle: 'Конструктор анализа',
    route: '/analytics',
    keywords: 'аналитика конструктор анализ графики',
  },
  {
    id: 'nav-explorer',
    label: 'Таблицы данных',
    subtitle: 'Поиск, фильтры, сортировка и экспорт CSV',
    route: '/explorer',
    keywords: 'таблицы данные explorer таблица sku',
  },
  {
    id: 'nav-reports',
    label: 'Отчёты',
    subtitle: 'Создание и история XLSX-отчётов',
    route: '/reports',
    keywords: 'отчёты reports xlsx экспорт скачать',
  },
  {
    id: 'nav-views',
    label: 'Сохранённые представления',
    subtitle: 'Сохранённые фильтры, показатели и параметры',
    route: '/views',
    keywords: 'сохранённые представления views избранное',
  },
  {
    id: 'nav-assortment',
    label: 'Ассортимент',
    subtitle: 'ABC/XYZ, прибыль, неликвид',
    route: '/analytics/assortment',
    keywords: 'ассортимент abc xyz неликвид новинки',
  },
  {
    id: 'nav-stocks',
    label: 'Стоки и OOS',
    subtitle: 'Остатки, покрытие, OOS-дни',
    route: '/analytics/stocks',
    keywords: 'стоки остатки oos склады',
  },
  {
    id: 'nav-ads',
    label: 'Реклама',
    subtitle: 'Расходы, ДРР, ROAS, кампании',
    route: '/analytics/ads',
    keywords: 'реклама дрр roas кампании',
  },
  {
    id: 'nav-funnel',
    label: 'Воронка продаж',
    subtitle: 'Просмотры, корзина, выкупы',
    route: '/analytics/funnel',
    keywords: 'воронка конверсия корзина',
  },
  {
    id: 'nav-reviews',
    label: 'Отзывы и вопросы',
    subtitle: 'Рейтинг, темы, ответы',
    route: '/analytics/reviews',
    keywords: 'отзывы вопросы рейтинг',
  },
  {
    id: 'nav-search',
    label: 'Поиск и позиции',
    subtitle: 'Запросы, показы, клики, позиции',
    route: '/analytics/search',
    keywords: 'поиск позиции запросы показы',
  },
  {
    id: 'nav-finance',
    label: 'Финансы',
    subtitle: 'Выручка, удержания, сверка',
    route: '/analytics/finance',
    keywords: 'финансы выручка сверка операции',
  },
  {
    id: 'nav-supplies',
    label: 'Поставки',
    subtitle: 'План, приёмка, склады',
    route: '/analytics/supplies',
    keywords: 'поставки приёмка склады',
  },
  {
    id: 'nav-prices',
    label: 'Цены и конкуренты',
    subtitle: 'Цены, скидки, конкуренты Ozon',
    route: '/analytics/prices',
    keywords: 'цены конкуренты скидки',
  },
  {
    id: 'nav-costs',
    label: 'Себестоимость',
    subtitle: 'Импорт, ручной ввод и история',
    route: '/costs',
    keywords: 'себестоимость cogs импорт затраты',
  },
  {
    id: 'nav-ai',
    label: 'ИИ-ассистент',
    subtitle: 'Вопросы по данным и показателям',
    route: '/ai',
    keywords: 'ии ассистент ai вопрос',
  },
  {
    id: 'nav-settings',
    label: 'Настройки',
    subtitle: 'Внешний вид, форматы, подключения',
    route: '/settings',
    keywords: 'настройки settings подключения синхронизация алерты',
  },
];

const ACTION_ITEMS: readonly CommandItem[] = [
  {
    id: 'action-report',
    label: 'Создать отчёт',
    subtitle: 'Перейти к созданию XLSX-отчёта',
    route: '/reports',
    keywords: 'создать отчёт новый экспорт xlsx',
  },
  {
    id: 'action-appearance',
    label: 'Внешний вид и форматы',
    subtitle: 'Тема, плотность, числа и даты',
    route: '/settings',
    queryParams: { section: 'appearance' },
    keywords: 'тема плотность формат чисел дат внешний вид',
  },
  {
    id: 'action-workspace',
    label: 'Настройки рабочего пространства',
    subtitle: 'Система, пользователь, часовой пояс и валюта',
    route: '/settings',
    queryParams: { section: 'workspace' },
    keywords: 'рабочее пространство workspace подключения синхронизация',
  },
];

@Component({
  selector: 'app-command-palette',
  imports: [A11yModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="command-layer">
        <div class="command-backdrop" aria-hidden="true" (click)="close()"></div>
        <section
          class="command-palette"
          role="dialog"
          aria-modal="true"
          aria-label="Глобальный поиск"
          cdkTrapFocus
        >
          <div class="command-search">
            <svg class="command-search-icon" viewBox="0 0 24 24" aria-hidden="true">
              <circle cx="11" cy="11" r="7" />
              <path d="M20 20l-3.5-3.5" />
            </svg>
            <input
              #searchInput
              class="command-input"
              type="text"
              role="combobox"
              aria-autocomplete="list"
              aria-expanded="true"
              aria-controls="command-results"
              [attr.aria-activedescendant]="activeItemId()"
              placeholder="Поиск разделов, метрик, представлений…"
              autocomplete="off"
              [value]="query()"
              (input)="onQueryInput($event)"
              (keydown)="onKeydown($event)"
            />
            <kbd class="command-kbd">Esc</kbd>
          </div>
          <div
            id="command-results"
            class="command-results"
            role="listbox"
            aria-label="Результаты поиска"
          >
            @if (groups().length === 0) {
              <p class="command-empty">Ничего не найдено</p>
            }
            @for (group of groups(); track group.label) {
              <div class="command-group" role="group" [attr.aria-label]="group.label">
                <h3 class="command-group-label">{{ group.label }}</h3>
                @for (item of group.items; track item.id) {
                  <button
                    type="button"
                    class="command-item"
                    role="option"
                    [id]="'command-item-' + itemIndex(item)"
                    [class.active]="itemIndex(item) === activeIndex()"
                    [attr.aria-selected]="itemIndex(item) === activeIndex()"
                    (click)="select(item)"
                    (mouseenter)="setActive(itemIndex(item))"
                  >
                    <span class="command-item-main">
                      <span class="command-item-label">{{ item.label }}</span>
                      @if (item.subtitle) {
                        <span class="command-item-sub">{{ item.subtitle }}</span>
                      }
                    </span>
                  </button>
                }
              </div>
            }
          </div>
        </section>
      </div>
    }
  `,
  styles: `
    .command-layer {
      position: fixed;
      inset: 0;
      z-index: var(--z-dialog);
      display: flex;
      justify-content: center;
      padding: max(var(--space-4), 10vh) var(--space-4) var(--space-4);
    }

    .command-backdrop {
      position: absolute;
      inset: 0;
      background: var(--color-overlay);
    }

    .command-palette {
      position: relative;
      display: flex;
      flex-direction: column;
      width: min(100%, var(--command-width));
      max-height: 70dvh;
      overflow: hidden;
      border: 1px solid var(--command-border);
      border-radius: var(--dialog-radius);
      background: var(--dialog-bg);
      box-shadow: var(--dialog-shadow);
      color: var(--color-text);
    }

    .command-search {
      display: flex;
      align-items: center;
      gap: var(--space-2-5);
      padding: var(--space-2) var(--space-4);
      border-bottom: 1px solid var(--color-border-subtle);
    }

    .command-search-icon {
      width: var(--button-icon-size);
      height: var(--button-icon-size);
      flex: none;
      fill: none;
      stroke: var(--color-text-muted);
      stroke-width: 1.7;
      stroke-linecap: round;
      stroke-linejoin: round;
    }

    .command-input {
      flex: 1;
      min-width: 0;
      min-height: var(--input-min-height);
      padding: var(--input-padding-y) 0;
      border: 0;
      background: transparent;
      color: var(--color-text);
      font: var(--type-body-lg);
      outline: none;
    }

    .command-input::placeholder {
      color: var(--color-placeholder);
    }

    .command-kbd {
      flex: none;
      padding: var(--space-0-5) var(--space-1-5);
      border: 1px solid var(--color-border);
      border-radius: var(--primitive-radius-xs);
      color: var(--color-text-muted);
      font: var(--type-body-sm);
    }

    .command-results {
      overflow-y: auto;
      padding: var(--space-2);
    }

    .command-empty {
      margin: 0;
      padding: var(--space-6) var(--space-3);
      color: var(--color-text-muted);
      font: var(--type-body);
      text-align: center;
    }

    .command-group + .command-group {
      margin-top: var(--space-1);
      padding-top: var(--space-1);
      border-top: 1px solid var(--color-border-subtle);
    }

    .command-group-label {
      margin: 0;
      padding: var(--space-2) var(--space-3) var(--space-1);
      color: var(--command-group-label-fg);
      font: var(--type-label-sm);
      letter-spacing: var(--primitive-font-tracking-wide);
      text-transform: uppercase;
    }

    .command-item {
      display: flex;
      box-sizing: border-box;
      width: 100%;
      min-height: var(--command-item-height);
      padding: var(--space-1-5) var(--space-3);
      align-items: center;
      border: 0;
      border-radius: var(--primitive-radius-md);
      background: transparent;
      color: var(--color-text);
      font: var(--type-body);
      text-align: left;
      cursor: pointer;
    }

    .command-item.active,
    .command-item:hover {
      background: var(--command-active-bg);
    }

    .command-item:focus-visible {
      outline: var(--focus-ring-width) solid var(--focus-ring-color);
      outline-offset: calc(var(--focus-ring-offset) * -1);
    }

    .command-item-main {
      display: flex;
      min-width: 0;
      flex-direction: column;
      gap: var(--space-0-5);
    }

    .command-item-label {
      font: var(--type-label);
    }

    .command-item-sub {
      overflow: hidden;
      color: var(--color-text-muted);
      font: var(--type-body-sm);
      text-overflow: ellipsis;
      white-space: nowrap;
    }
  `,
})
export class CommandPalette {
  private readonly router = inject(Router);
  private readonly metricsApi = inject(MetricsApi);
  private readonly savedViews = inject(SavedViewsService);

  readonly open = input(false);
  readonly closed = output<void>();

  protected readonly query = signal('');
  protected readonly activeIndex = signal(0);
  private readonly metrics = signal<MetricDefinition[]>([]);
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');
  private previouslyFocused: HTMLElement | null = null;

  protected readonly groups = computed<CommandGroup[]>(() => {
    const query = this.query().trim().toLowerCase();
    const matches = (item: CommandItem): boolean => {
      if (!query) {
        return true;
      }
      const haystack = `${item.label} ${item.subtitle ?? ''} ${item.keywords}`.toLowerCase();
      return query
        .split(/\s+/)
        .filter(Boolean)
        .every((token) => haystack.includes(token));
    };

    const result: CommandGroup[] = [];
    if (query) {
      const metricItems = this.metrics()
        .map<CommandItem>((metric) => ({
          id: `metric:${metric.code}`,
          label: metric.title,
          subtitle: metric.available ? metric.formula : `${metric.formula} · недоступно`,
          route: '/analytics',
          queryParams: { metric: metric.code },
          keywords:
            `${metric.code} ${metric.title} ${metric.formula} ${metric.note ?? ''}`.toLowerCase(),
        }))
        .filter(matches)
        .slice(0, 10);
      if (metricItems.length > 0) {
        result.push({ label: 'Метрики', items: metricItems });
      }
    }
    result.push(
      { label: 'Навигация', items: NAVIGATION_ITEMS.filter(matches) },
      { label: 'Действия', items: ACTION_ITEMS.filter(matches) },
    );
    const views = this.savedViews.views().map<CommandItem>((view) => ({
      id: `view:${view.id}`,
      label: view.name,
      subtitle: view.description ?? SAVED_VIEW_SECTION_LABELS[view.section],
      route: view.route,
      queryParams: this.savedViews.resolveQueryParams(view),
      keywords: `${view.name} ${view.description ?? ''} ${view.route}`.toLowerCase(),
    }));
    const matchingViews = views.filter(matches);
    if (matchingViews.length > 0) {
      result.push({ label: 'Сохранённые представления', items: matchingViews.slice(0, 8) });
    }

    return result.filter((group) => group.items.length > 0);
  });
  protected readonly flatItems = computed(() => this.groups().flatMap((group) => group.items));
  protected readonly activeItemId = computed(() => {
    const item = this.flatItems()[this.activeIndex()];
    return item ? `command-item-${this.activeIndex()}` : null;
  });

  private readonly handleDocumentKeydown = (event: KeyboardEvent): void => {
    if (event.key === 'Escape' && this.open()) {
      event.preventDefault();
      this.close();
    }
  };

  constructor() {
    effect(() => {
      if (this.open()) {
        untracked(() => {
          this.query.set('');
          this.activeIndex.set(0);
          this.previouslyFocused =
            document.activeElement instanceof HTMLElement ? document.activeElement : null;
          document.addEventListener('keydown', this.handleDocumentKeydown);
          this.fetchMetrics();
        });
      } else {
        document.removeEventListener('keydown', this.handleDocumentKeydown);
      }
    });

    effect(() => {
      if (this.open() && this.searchInput()) {
        untracked(() => this.searchInput()?.nativeElement.focus());
      }
    });

    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener('keydown', this.handleDocumentKeydown);
    });
  }

  protected itemIndex(item: CommandItem): number {
    return this.flatItems().indexOf(item);
  }

  protected setActive(index: number): void {
    if (index >= 0) {
      this.activeIndex.set(index);
    }
  }

  protected onQueryInput(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
    this.activeIndex.set(0);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const items = this.flatItems();
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      if (items.length > 0) {
        this.activeIndex.update((index) => (index + 1) % items.length);
      }
      return;
    }
    if (event.key === 'ArrowUp') {
      event.preventDefault();
      if (items.length > 0) {
        this.activeIndex.update((index) => (index - 1 + items.length) % items.length);
      }
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      const item = items[this.activeIndex()];
      if (item) {
        this.select(item);
      }
      return;
    }
    if (event.key === 'Escape') {
      event.preventDefault();
      this.close();
    }
  }

  protected select(item: CommandItem): void {
    this.close();
    if (!item.route) {
      return;
    }
    const params = item.queryParams ?? {};
    if (Object.keys(params).length > 0) {
      void this.router.navigate([item.route], { queryParams: params });
    } else {
      void this.router.navigateByUrl(item.route);
    }
  }

  protected close(): void {
    this.closed.emit();
    const target = this.previouslyFocused;
    this.previouslyFocused = null;
    if (target?.isConnected) {
      target.focus();
    }
  }

  private fetchMetrics(): void {
    this.metricsApi
      .list()
      .pipe(catchError(() => of([])))
      .subscribe((metrics) => this.metrics.set(metrics));
  }
}
