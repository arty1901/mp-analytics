import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { Router, RouterLink } from '@angular/router';
import {
  SavedViewsService,
  type SavedView,
  type SavedViewSection,
} from '../../core/saved-views/saved-views.service';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { formatMskDate, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { pluralizeRu } from '../../shared/format/plural';
import {
  SavedViewDialog,
  type SavedViewFormValue,
} from '../../shared/saved-views/saved-view-dialog';

type SectionFilter = 'all' | SavedViewSection;
type SortOrder = 'updated' | 'name';

const SECTION_LABELS: Record<SavedViewSection, string> = {
  overview: 'Обзор',
  analytics: 'Аналитика',
  explorer: 'Таблицы данных',
};

const SECTION_OPTIONS: readonly { value: SectionFilter; label: string }[] = [
  { value: 'all', label: 'Все разделы' },
  { value: 'overview', label: 'Обзор' },
  { value: 'analytics', label: 'Аналитика' },
  { value: 'explorer', label: 'Таблицы данных' },
];

const PARAM_LABELS: Record<string, string> = {
  from: 'Период с',
  to: 'Период по',
  marketplace: 'Маркетплейс',
  metric: 'Показатель',
  secondary: 'Второй показатель',
  groupBy: 'Группировка',
  chartType: 'График',
  compare: 'Сравнение',
  dataset: 'Набор данных',
  search: 'Поиск',
  category: 'Категория',
  sort: 'Сортировка',
  hidden: 'Скрытые колонки',
  density: 'Плотность',
};

const DATASET_LABELS: Record<string, string> = {
  sku: 'Продажи и прибыль по SKU',
  assortment: 'Ассортимент ABC/XYZ',
  stocks: 'Стоки и OOS',
  'finance-operations': 'Финансовые операции',
  costs: 'Себестоимость',
};

const METRIC_LABELS: Record<string, string> = {
  gmvOrdered: 'GMV заказанный',
  gmvBought: 'GMV выкупленный',
  grossProfit: 'Валовая прибыль',
  grossMarginPercent: 'Маржа',
  orders: 'Заказы',
  buyouts: 'Выкупы',
  cancellations: 'Отмены',
  returns: 'Возвраты',
  averageCheck: 'Средний чек',
  cogs: 'Себестоимость',
};

const COLUMN_LABELS: Record<string, string> = {
  sku: 'SKU',
  title: 'Название',
  category: 'Категория',
  marketplace: 'Маркетплейс',
  orders: 'Заказы',
  buyouts: 'Выкупы',
  cancellations: 'Отмены',
  returns: 'Возвраты',
  gmvOrdered: 'GMV заказанный',
  gmvBought: 'GMV выкупленный',
  cogs: 'Себестоимость',
  grossProfit: 'Валовая прибыль',
  grossMarginPercent: 'Маржа',
  averageCheck: 'Средний чек',
  unitsWithoutCost: 'Ед. без себестоимости',
  cogsComplete: 'Себестоимость указана',
  abcRevenue: 'ABC (выручка)',
  abcProfit: 'ABC (прибыль)',
  xyz: 'XYZ',
  unitsBought: 'Выкуплено',
  gmvSharePercent: 'Доля GMV',
  grossProfitSharePercent: 'Доля прибыли',
  coefficientOfVariationPercent: 'CV',
  latestStock: 'Остаток',
  deadStock: 'Неликвид',
  isNew: 'Новинка',
  currentStock: 'Остаток',
  daysOfCover: 'Покрытие',
  turnoverDays: 'Оборот',
  avgDailySales: 'Продажи в день',
  oosDays: 'OOS-дни',
  observedDays: 'Наблюдений',
  lostSalesUnits: 'Упущенные продажи',
  lostSalesEstimate: 'Оценка упущенных продаж',
  stockValue: 'Стоимость остатка',
  stockKnown: 'Остаток известен',
  warehouses: 'Склады',
  operationDate: 'Дата',
  operationTypeLabel: 'Тип операции',
  orderNumber: 'Заказ',
  amount: 'Сумма',
  cost: 'Себестоимость',
  packagingCost: 'Упаковка',
  otherCosts: 'Прочие расходы',
  totalUnitCost: 'Итого за ед.',
  effectiveFrom: 'Действует с',
  note: 'Комментарий',
  createdBy: 'Автор',
};

const GROUP_LABELS: Record<string, string> = {
  day: 'по дням',
  week: 'по неделям',
  month: 'по месяцам',
  category: 'по категориям',
  marketplace: 'по маркетплейсам',
  sku: 'по SKU',
};

const CHART_LABELS: Record<string, string> = {
  line: 'линейный',
  area: 'с областями',
  bar: 'столбчатый',
  horizontalBar: 'горизонтальный',
  stackedBar: 'с накоплением',
};

@Component({
  selector: 'app-saved-views-page',
  imports: [MatButtonModule, MatCardModule, MskDateTimePipe, RouterLink, SavedViewDialog],
  templateUrl: './saved-views-page.html',
  styleUrl: './saved-views-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SavedViewsPage {
  private readonly router = inject(Router);
  private readonly preferences = inject(PreferencesService);
  protected readonly savedViews = inject(SavedViewsService);

  protected readonly sectionOptions = SECTION_OPTIONS;
  protected readonly search = signal('');
  protected readonly sectionFilter = signal<SectionFilter>('all');
  protected readonly favoritesOnly = signal(false);
  protected readonly sort = signal<SortOrder>('updated');
  protected readonly status = signal<string | null>(null);
  protected readonly editingView = signal<SavedView | null>(null);
  protected readonly dialogOpen = signal(false);
  protected readonly pendingDeleteId = signal<string | null>(null);

  protected readonly hasActiveFilters = computed(
    () => this.search().trim() !== '' || this.sectionFilter() !== 'all' || this.favoritesOnly(),
  );
  protected readonly filteredViews = computed<SavedView[]>(() => {
    const search = this.search().trim().toLowerCase();
    const section = this.sectionFilter();
    const favoritesOnly = this.favoritesOnly();
    const views = this.savedViews.views().filter((view) => {
      if (section !== 'all' && view.section !== section) {
        return false;
      }
      if (favoritesOnly && !view.favorites) {
        return false;
      }
      if (!search) {
        return true;
      }
      const haystack = [
        view.name,
        view.description ?? '',
        view.section,
        SECTION_LABELS[view.section],
        view.route,
        view.dataset ?? '',
        ...(view.metricIds ?? []),
        view.groupBy ?? '',
        view.chartType ?? '',
        ...Object.entries(view.queryParams).map(([key, value]) => `${key} ${value}`),
      ]
        .join(' ')
        .toLowerCase();
      return haystack.includes(search);
    });
    const direction = this.sort();
    return [...views].sort((left, right) => {
      if (direction === 'name') {
        return left.name.localeCompare(right.name, 'ru', {
          numeric: true,
          sensitivity: 'base',
        });
      }
      return Date.parse(right.updatedAt) - Date.parse(left.updatedAt);
    });
  });

  protected onSearchInput(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
  }

  protected onSectionChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as SectionFilter;
    this.sectionFilter.set(
      SECTION_OPTIONS.some((option) => option.value === value) ? value : 'all',
    );
  }

  protected onFavoritesChange(event: Event): void {
    this.favoritesOnly.set((event.target as HTMLInputElement).checked);
  }

  protected onSortChange(event: Event): void {
    this.sort.set((event.target as HTMLSelectElement).value === 'name' ? 'name' : 'updated');
  }

  protected resetFilters(): void {
    this.search.set('');
    this.sectionFilter.set('all');
    this.favoritesOnly.set(false);
  }

  protected openView(view: SavedView): void {
    void this.router.navigate([view.route], {
      queryParams: this.savedViews.resolveQueryParams(view),
    });
  }

  protected duplicateView(view: SavedView): void {
    const copy = this.savedViews.duplicate(view.id);
    if (copy) {
      this.status.set(`Создано представление «${copy.name}»`);
    }
  }

  protected openRename(view: SavedView): void {
    this.editingView.set(view);
    this.dialogOpen.set(true);
  }

  protected closeRename(): void {
    this.dialogOpen.set(false);
    this.editingView.set(null);
  }

  protected saveRename(value: SavedViewFormValue): void {
    const view = this.editingView();
    if (!view) {
      return;
    }
    this.savedViews.update(view.id, {
      name: value.name,
      description: value.description || undefined,
      favorites: value.favorites,
      periodMode: value.periodMode,
    });
    this.status.set(`Представление «${value.name.trim()}» обновлено`);
    this.closeRename();
  }

  protected requestDelete(view: SavedView): void {
    this.pendingDeleteId.set(view.id);
  }

  protected cancelDelete(): void {
    this.pendingDeleteId.set(null);
  }

  protected confirmDelete(view: SavedView): void {
    this.savedViews.remove(view.id);
    this.pendingDeleteId.set(null);
    this.status.set(`Представление «${view.name}» удалено`);
  }

  protected toggleFavorite(view: SavedView): void {
    this.savedViews.toggleFavorite(view.id);
  }

  protected sectionLabel(section: SavedViewSection): string {
    return SECTION_LABELS[section];
  }

  protected paramEntries(view: SavedView): { key: string; text: string }[] {
    const entries: { key: string; text: string }[] = [];
    const from = view.queryParams['from'];
    const to = view.queryParams['to'];
    const hasPeriodRange = Boolean(from && to);
    if (hasPeriodRange) {
      entries.push({ key: 'period', text: `Период: ${this.periodText(view, from, to)}` });
    }
    for (const [key, value] of Object.entries(view.queryParams)) {
      if (hasPeriodRange && (key === 'from' || key === 'to')) {
        continue;
      }
      entries.push({ key, text: `${PARAM_LABELS[key] ?? key}: ${this.paramValue(key, value)}` });
    }
    return entries;
  }

  private periodText(view: SavedView, from: string, to: string): string {
    if (view.periodMode === 'relative') {
      const days = inclusivePeriodDays(from, to);
      if (days !== null) {
        const adjective = pluralizeRu(days, 'последний', 'последние', 'последние');
        const noun = pluralizeRu(days, 'день', 'дня', 'дней');
        return `${adjective} ${days} ${noun}`;
      }
    }
    return `${this.formatDate(from)} – ${this.formatDate(to)}`;
  }

  private formatDate(value: string): string {
    return formatMskDate(value, { dateFormat: this.preferences.dateFormat() });
  }

  private paramValue(key: string, value: string): string {
    if (key === 'marketplace') {
      return value === 'wb' ? 'WB' : value === 'ozon' ? 'Ozon' : value;
    }
    if (key === 'dataset') {
      return DATASET_LABELS[value] ?? value;
    }
    if (key === 'metric' || key === 'secondary') {
      return METRIC_LABELS[value] ?? value;
    }
    if (key === 'groupBy') {
      return GROUP_LABELS[value] ?? value;
    }
    if (key === 'chartType') {
      return CHART_LABELS[value] ?? value;
    }
    if (key === 'compare') {
      return value === '1' ? 'да' : 'нет';
    }
    if (key === 'density') {
      return value === 'compact' ? 'компактная' : 'стандартная';
    }
    if (key === 'hidden') {
      return value
        .split(',')
        .map((column) => column.trim())
        .filter(Boolean)
        .map((column) => COLUMN_LABELS[column] ?? column)
        .join(', ');
    }
    if (key === 'sort') {
      return value
        .split(',')
        .map((rule) => {
          const [column = '', direction = ''] = rule.split(':');
          if (!column.trim()) {
            return '';
          }
          const label = COLUMN_LABELS[column.trim()] ?? column.trim();
          const arrow = direction === 'asc' ? ' ↑' : direction === 'desc' ? ' ↓' : '';
          return `${label}${arrow}`;
        })
        .filter(Boolean)
        .join(', ');
    }
    if (key === 'from' || key === 'to') {
      return this.formatDate(value);
    }
    return value;
  }
}

function inclusivePeriodDays(from: string, to: string): number | null {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(from) || !/^\d{4}-\d{2}-\d{2}$/.test(to)) {
    return null;
  }
  const fromMs = Date.parse(`${from}T00:00:00Z`);
  const toMs = Date.parse(`${to}T00:00:00Z`);
  if (!Number.isFinite(fromMs) || !Number.isFinite(toMs) || toMs < fromMs) {
    return null;
  }
  return Math.round((toMs - fromMs) / 86_400_000) + 1;
}
