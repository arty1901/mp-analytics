import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, Observable, catchError, map, of, switchMap } from 'rxjs';
import type { MarketplaceValue } from '../../core/api/api.models';
import { CostsApi } from '../../core/api/costs-api.service';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { SummaryApi } from '../../core/api/summary-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { CountPipe } from '../../shared/format/count.pipe';
import { DecimalPipe } from '../../shared/format/decimal.pipe';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, type PeriodRange } from '../../shared/format/period';
import { pluralizeRu } from '../../shared/format/plural';
import { DetailDrawer } from '../../shared/layout/detail-drawer';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { SaveViewButton } from '../../shared/saved-views/save-view-button';
import {
  EXPLORER_DATASETS,
  applyColumnFilters,
  applySearch,
  applySort,
  buildAssortmentRows,
  buildCostRows,
  buildFinanceOperationRows,
  buildSkuRows,
  buildStockRows,
  explorerDatasetDefinition,
  groupRows,
  paginate,
  parseExplorerQuery,
  toCsv,
  toExplorerQuery,
  virtualWindow,
  type ExplorerColumn,
  type ExplorerDatasetId,
  type ExplorerGroup,
  type ExplorerQueryState,
  type ExplorerRow,
  type ExplorerSortRule,
  type ExplorerValue,
} from './explorer-model';

const MIN_COLUMN_WIDTH = 80;
const VIRTUAL_VIEWPORT_HEIGHT = 260;
const VIRTUAL_OVERSCAN = 4;
const DEFAULT_COLUMN_WIDTHS: Record<string, number> = {
  text: 170,
  integer: 110,
  decimal: 120,
  money: 150,
  percent: 110,
  date: 120,
  boolean: 110,
};

@Component({
  selector: 'app-explorer-page',
  imports: [
    CountPipe,
    DecimalPipe,
    DetailDrawer,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MoneyPipe,
    MskDatePipe,
    NgTemplateOutlet,
    PercentPipe,
    PeriodSelector,
    RouterLink,
    SaveViewButton,
  ],
  templateUrl: './explorer-page.html',
  styleUrl: './explorer-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExplorerPage {
  private readonly summaryApi = inject(SummaryApi);
  private readonly dashboardsApi = inject(DashboardsApi);
  private readonly costsApi = inject(CostsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly initialQuery = parseExplorerQuery(this.route.snapshot.queryParamMap);

  protected readonly datasets = EXPLORER_DATASETS;
  protected readonly dataset = signal<ExplorerDatasetId>(this.initialQuery.dataset);
  protected readonly period = signal<PeriodRange>(this.initialQuery.period);
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>(this.initialQuery.marketplace);
  protected readonly category = signal(this.initialQuery.category);
  protected readonly search = signal(this.initialQuery.search);
  protected readonly groupBy = signal(this.initialQuery.groupBy);
  protected readonly density = signal<'standard' | 'compact'>(this.initialQuery.density);
  protected readonly sortRules = signal<ExplorerSortRule[]>(this.initialQuery.sort);

  protected readonly rows = signal<ExplorerRow[]>([]);
  protected readonly categories = signal<string[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly hiddenColumns = signal<string[]>(this.initialQuery.hidden);
  protected readonly pinnedColumns = signal<string[]>([
    explorerDatasetDefinition(this.initialQuery.dataset).columns[0]?.key ?? '',
  ]);
  protected readonly columnOrder = signal<string[]>(
    explorerDatasetDefinition(this.initialQuery.dataset).columns.map((column) => column.key),
  );
  protected readonly columnWidths = signal<Record<string, number>>({});
  protected readonly columnsOpen = signal(false);

  protected readonly page = signal(1);
  protected readonly pageSize = signal(50);
  protected readonly scrollTop = signal(0);
  protected readonly selectedRow = signal<ExplorerRow | null>(null);
  protected readonly drawerOpen = signal(false);

  private readonly reloadTick = signal(0);
  private readonly categoryAwareDataset = computed(
    () =>
      this.dataset() === 'assortment' ||
      this.dataset() === 'stocks' ||
      this.dataset() === 'finance-operations',
  );
  private readonly requestState = computed(() => ({
    dataset: this.dataset(),
    period: this.period(),
    marketplace: this.dataset() === 'costs' ? '' : this.marketplace(),
    category: this.categoryAwareDataset() ? this.category() : '',
    tick: this.reloadTick(),
  }));
  private readonly currentQueryState = computed(() => ({
    dataset: this.dataset(),
    period: this.period(),
    marketplace: this.dataset() === 'costs' ? '' : this.marketplace(),
    category: this.dataset() === 'costs' ? '' : this.category(),
    search: this.search().trim(),
    groupBy: this.groupBy(),
    density: this.density(),
    sort: this.sortRules(),
    hidden: this.hiddenColumns(),
  }));

  protected readonly definition = computed(() => explorerDatasetDefinition(this.dataset()));
  protected readonly orderedColumns = computed<ExplorerColumn[]>(() => {
    const definition = this.definition();
    const byKey = new Map(definition.columns.map((column) => [column.key, column]));
    const order = this.columnOrder();
    const ordered = order
      .map((key) => byKey.get(key))
      .filter((column): column is ExplorerColumn => Boolean(column));
    const missing = definition.columns.filter((column) => !order.includes(column.key));
    return [...ordered, ...missing];
  });
  protected readonly visibleColumns = computed(() =>
    this.orderedColumns().filter((column) => !this.hiddenColumns().includes(column.key)),
  );
  protected readonly groupOptions = computed(() =>
    this.orderedColumns().filter((column) => column.kind === 'text'),
  );
  protected readonly categoryOptions = computed(() => {
    const options = [...this.categories()];
    const current = this.category();
    if (current && !options.includes(current)) {
      options.unshift(current);
    }
    return options;
  });
  protected readonly filterChips = computed(() => {
    const chips: { key: 'marketplace' | 'category' | 'search'; label: string }[] = [];
    if (this.dataset() !== 'costs' && this.marketplace()) {
      chips.push({
        key: 'marketplace',
        label: `Маркетплейс: ${this.marketplace() === 'wb' ? 'WB' : 'Ozon'}`,
      });
    }
    if (this.dataset() !== 'costs' && this.category()) {
      chips.push({ key: 'category', label: `Категория: ${this.category()}` });
    }
    const search = this.search().trim();
    if (search) {
      chips.push({ key: 'search', label: `Поиск: ${search}` });
    }
    return chips;
  });
  protected readonly filteredRows = computed<ExplorerRow[]>(() => {
    const columnKeys = new Set(this.orderedColumns().map((column) => column.key));
    const filters: Record<string, string> = {};
    if (this.category() && columnKeys.has('category')) {
      filters['category'] = this.category();
    }
    if (this.marketplace() && columnKeys.has('marketplace')) {
      filters['marketplace'] = this.marketplace();
    }
    let result = applyColumnFilters(this.rows(), filters);
    result = applySearch(result, this.search(), this.visibleColumns());
    return applySort(result, this.sortRules(), this.visibleColumns());
  });
  protected readonly groupedRows = computed<ExplorerGroup[]>(() =>
    groupRows(this.filteredRows(), this.groupBy(), this.visibleColumns()),
  );
  protected readonly summaryColumns = computed(() =>
    this.visibleColumns().filter((column) =>
      (['money', 'integer', 'decimal', 'percent'] as const).includes(
        column.kind as 'money' | 'integer' | 'decimal' | 'percent',
      ),
    ),
  );
  protected readonly paged = computed(() =>
    paginate(this.filteredRows(), this.page(), this.pageSize()),
  );
  protected readonly rowHeight = computed(() => (this.density() === 'compact' ? 36 : 40));
  protected readonly virtual = computed(() =>
    virtualWindow(
      this.paged().rows,
      this.scrollTop(),
      VIRTUAL_VIEWPORT_HEIGHT,
      this.rowHeight(),
      VIRTUAL_OVERSCAN,
    ),
  );
  protected readonly gridTemplateColumns = computed(() =>
    this.visibleColumns()
      .map((column) => `${this.widthFor(column)}px`)
      .join(' '),
  );
  protected readonly pageRange = computed(() => {
    const page = this.paged();
    if (page.total === 0) {
      return { start: 0, end: 0 };
    }
    const start = (page.page - 1) * page.pageSize + 1;
    return { start, end: Math.min(page.total, page.page * page.pageSize) };
  });
  protected rowsLabel(count: number): string {
    return `${count} ${pluralizeRu(count, 'строка', 'строки', 'строк')}`;
  }
  protected readonly selectedTitle = computed(() => {
    const row = this.selectedRow();
    if (!row) {
      return '';
    }
    const firstColumn = this.definition().columns[0];
    return firstColumn ? this.asText(firstColumn.getValue(row)) : 'Запись';
  });
  protected readonly selectedSubtitle = computed(() => `Набор данных: ${this.definition().label}`);
  protected readonly analyticsLinkParams = computed<Record<string, string>>(() => {
    const params: Record<string, string> = {
      metric: 'gmvBought',
      from: this.period().from,
      to: this.period().to,
      groupBy: 'sku',
    };
    if (this.marketplace()) {
      params['marketplace'] = this.marketplace();
    }
    return params;
  });
  protected readonly savedViewParams = computed(() => toExplorerQuery(this.currentQueryState()));

  private resizeCleanup: (() => void) | null = null;

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.applyQueryState(parseExplorerQuery(params));
    });

    toObservable(this.requestState)
      .pipe(
        switchMap(({ dataset, period, marketplace, category }) => {
          this.error.set(null);
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }
          this.rows.set([]);
          this.categories.set([]);
          this.loading.set(true);
          this.page.set(1);
          this.scrollTop.set(0);
          return this.fetchDataset(dataset, period, marketplace, category).pipe(
            map((result) => ({ result, error: null as string | null })),
            catchError((failure: unknown) => of({ result: null, error: problemTitle(failure) })),
          );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(({ result, error }) => {
        this.loading.set(false);
        if (result) {
          this.rows.set(result.rows);
          this.categories.set(result.categories);
          this.error.set(null);
        } else {
          this.rows.set([]);
          this.error.set(error);
        }
      });

    this.destroyRef.onDestroy(() => this.resizeCleanup?.());
  }

  private applyQueryState(query: ExplorerQueryState): void {
    this.dataset.set(query.dataset);
    this.period.set(query.period);
    this.marketplace.set(query.dataset === 'costs' ? '' : query.marketplace);
    this.category.set(query.dataset === 'costs' ? '' : query.category);
    this.search.set(query.search);
    this.groupBy.set(query.groupBy);
    this.density.set(query.density);
    this.sortRules.set(query.sort);
    this.hiddenColumns.set(query.hidden);
    const definition = explorerDatasetDefinition(query.dataset);
    const keys = definition.columns.map((column) => column.key);
    this.columnOrder.set(keys);
    this.pinnedColumns.set([keys[0] ?? '']);
    this.columnWidths.set({});
    this.columnsOpen.set(false);
    this.resetViewport();
    this.closeDrawer();
  }

  protected onDatasetChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as ExplorerDatasetId;
    if (!this.datasets.some((dataset) => dataset.id === value) || value === this.dataset()) {
      return;
    }
    this.dataset.set(value);
    if (value === 'costs') {
      this.marketplace.set('');
      this.category.set('');
    }
    const definition = explorerDatasetDefinition(value);
    const keys = definition.columns.map((column) => column.key);
    this.columnOrder.set(keys);
    this.hiddenColumns.set([]);
    this.pinnedColumns.set([keys[0] ?? '']);
    this.columnWidths.set({});
    this.sortRules.set([]);
    this.groupBy.set('');
    this.category.set('');
    this.categories.set([]);
    this.page.set(1);
    this.scrollTop.set(0);
    this.columnsOpen.set(false);
    this.closeDrawer();
  }

  protected onPeriodChange(period: PeriodRange): void {
    this.period.set(period);
    this.resetViewport();
  }

  protected onMarketplaceChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.marketplace.set(value === 'wb' || value === 'ozon' ? value : '');
    this.resetViewport();
  }

  protected onCategoryChange(event: Event): void {
    this.category.set((event.target as HTMLSelectElement).value);
    this.resetViewport();
  }

  protected onSearchInput(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
    this.resetViewport();
  }

  protected removeFilterChip(key: 'marketplace' | 'category' | 'search'): void {
    if (key === 'marketplace') {
      this.marketplace.set('');
    } else if (key === 'category') {
      this.category.set('');
    } else {
      this.search.set('');
    }
    this.resetViewport();
  }

  protected chipRemoveLabel(key: 'marketplace' | 'category' | 'search'): string {
    switch (key) {
      case 'marketplace':
        return 'Сбросить маркетплейс';
      case 'category':
        return 'Сбросить категорию';
      default:
        return 'Сбросить поиск';
    }
  }

  protected resetFilters(): void {
    this.marketplace.set('');
    this.category.set('');
    this.search.set('');
    this.groupBy.set('');
    this.resetViewport();
  }

  protected onSort(column: ExplorerColumn, event: Event): void {
    const shiftKey = 'shiftKey' in event && Boolean((event as MouseEvent).shiftKey);
    const rules = this.sortRules();
    const existingIndex = rules.findIndex((rule) => rule.key === column.key);
    let next: ExplorerSortRule[];
    if (shiftKey) {
      if (existingIndex === -1) {
        next = [...rules, { key: column.key, direction: 'asc' }];
      } else {
        const existing = rules[existingIndex]!;
        next = rules.map((rule, index) =>
          index === existingIndex
            ? { ...rule, direction: existing.direction === 'asc' ? 'desc' : 'asc' }
            : rule,
        );
      }
    } else if (existingIndex === 0 && rules.length === 1) {
      const existing = rules[0]!;
      next = existing.direction === 'asc' ? [{ key: column.key, direction: 'desc' }] : [];
    } else {
      next = [{ key: column.key, direction: 'asc' }];
    }
    this.sortRules.set(next);
    this.resetViewport();
  }

  protected sortIndicator(key: string): string {
    const index = this.sortRules().findIndex((rule) => rule.key === key);
    if (index === -1) {
      return '';
    }
    const rule = this.sortRules()[index]!;
    return `${index + 1}${rule.direction === 'asc' ? '↑' : '↓'}`;
  }

  protected ariaSort(key: string): 'ascending' | 'descending' | 'none' | 'other' {
    const index = this.sortRules().findIndex((rule) => rule.key === key);
    if (index === -1) {
      return 'none';
    }
    if (index > 0) {
      return 'other';
    }
    return this.sortRules()[0]?.direction === 'asc' ? 'ascending' : 'descending';
  }

  protected onGroupByChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    if (value && !this.groupOptions().some((column) => column.key === value)) {
      return;
    }
    this.groupBy.set(value);
    this.resetViewport();
  }

  protected onDensityChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.density.set(value === 'compact' ? 'compact' : 'standard');
    this.scrollTop.set(0);
  }

  protected toggleColumnsPanel(): void {
    this.columnsOpen.update((open) => !open);
  }

  protected closeColumnsPanel(): void {
    this.columnsOpen.set(false);
  }

  protected isHidden(key: string): boolean {
    return this.hiddenColumns().includes(key);
  }

  protected toggleColumn(key: string, event: Event): void {
    const input = event.target as HTMLInputElement;
    if (this.isHidden(key)) {
      this.hiddenColumns.update((hidden) => hidden.filter((item) => item !== key));
      return;
    }
    if (this.visibleColumns().length <= 1) {
      input.checked = true;
      return;
    }
    this.hiddenColumns.update((hidden) => [...hidden, key]);
  }

  protected moveColumn(key: string, direction: -1 | 1): void {
    const order = [...this.columnOrder()];
    const index = order.indexOf(key);
    const target = index + direction;
    if (index === -1 || target < 0 || target >= order.length) {
      return;
    }
    const [moved] = order.splice(index, 1);
    if (moved) {
      order.splice(target, 0, moved);
    }
    this.columnOrder.set(order);
  }

  protected isPinned(key: string): boolean {
    return this.pinnedColumns().includes(key);
  }

  protected togglePin(key: string): void {
    this.pinnedColumns.update((pinned) =>
      pinned.includes(key) ? pinned.filter((item) => item !== key) : [...pinned, key],
    );
  }

  protected pinnedLeft(key: string): number | null {
    if (!this.isPinned(key)) {
      return null;
    }
    let left = 0;
    for (const column of this.visibleColumns()) {
      if (column.key === key) {
        return left;
      }
      if (this.isPinned(column.key)) {
        left += this.widthFor(column);
      }
    }
    return 0;
  }

  protected widthFor(column: ExplorerColumn): number {
    return this.columnWidths()[column.key] ?? DEFAULT_COLUMN_WIDTHS[column.kind] ?? 150;
  }

  protected startResize(event: MouseEvent, column: ExplorerColumn): void {
    event.preventDefault();
    event.stopPropagation();
    this.resizeCleanup?.();
    const startX = event.clientX;
    const startWidth = this.widthFor(column);
    const move = (moveEvent: MouseEvent): void => {
      const width = Math.max(MIN_COLUMN_WIDTH, Math.round(startWidth + moveEvent.clientX - startX));
      this.columnWidths.update((widths) => ({ ...widths, [column.key]: width }));
    };
    const up = (): void => {
      document.removeEventListener('mousemove', move);
      document.removeEventListener('mouseup', up);
      this.resizeCleanup = null;
    };
    document.addEventListener('mousemove', move);
    document.addEventListener('mouseup', up);
    this.resizeCleanup = up;
  }

  protected onScroll(event: Event): void {
    this.scrollTop.set((event.target as HTMLElement).scrollTop);
  }

  protected onPageSizeChange(event: Event): void {
    const value = Number((event.target as HTMLSelectElement).value);
    this.pageSize.set(value === 100 || value === 250 ? value : 50);
    this.resetViewport();
  }

  protected previousPage(): void {
    const current = this.paged().page;
    if (current > 1) {
      this.page.set(current - 1);
      this.scrollTop.set(0);
    }
  }

  protected nextPage(): void {
    const current = this.paged().page;
    if (current < this.paged().totalPages) {
      this.page.set(current + 1);
      this.scrollTop.set(0);
    }
  }

  protected openRecord(row: ExplorerRow): void {
    this.selectedRow.set(row);
    this.drawerOpen.set(true);
  }

  protected closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  protected onRowKeydown(event: KeyboardEvent, row: ExplorerRow): void {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      this.openRecord(row);
    }
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected exportCsv(): void {
    const csv = toCsv(this.filteredRows(), this.visibleColumns());
    if (typeof URL.createObjectURL !== 'function') {
      return;
    }
    const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `explorer-${this.dataset()}.csv`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => {
      if (typeof URL.revokeObjectURL === 'function') {
        URL.revokeObjectURL(url);
      }
    }, 0);
  }

  protected asText(value: ExplorerValue): string {
    if (value === null || value === undefined || value === '') {
      return '—';
    }
    if (typeof value === 'boolean') {
      return value ? 'Да' : 'Нет';
    }
    return String(value);
  }

  protected asNumber(value: ExplorerValue): number | null {
    return typeof value === 'number' && Number.isFinite(value) ? value : null;
  }

  protected asDate(value: ExplorerValue): string | null {
    return typeof value === 'string' ? value : null;
  }

  private resetViewport(): void {
    this.page.set(1);
    this.scrollTop.set(0);
  }

  private fetchDataset(
    dataset: ExplorerDatasetId,
    period: PeriodRange,
    marketplace: '' | MarketplaceValue,
    category: string,
  ): Observable<{ rows: ExplorerRow[]; categories: string[] }> {
    const baseQuery = {
      from: period.from,
      to: period.to,
      marketplace: marketplace || undefined,
      category: category || undefined,
    };
    switch (dataset) {
      case 'sku':
        return this.summaryApi
          .getSummary({
            from: period.from,
            to: period.to,
            marketplace: marketplace || undefined,
          })
          .pipe(
            map((response) => {
              const rows = buildSkuRows(response);
              const categories = uniqueStrings(rows.map((row) => row['category']));
              return { rows, categories };
            }),
          );
      case 'assortment':
        return this.dashboardsApi.getAssortment(baseQuery).pipe(
          map((response) => ({
            rows: buildAssortmentRows(response),
            categories: response.categories,
          })),
        );
      case 'stocks':
        return this.dashboardsApi.getStocks(baseQuery).pipe(
          map((response) => ({
            rows: buildStockRows(response),
            categories: response.categories,
          })),
        );
      case 'finance-operations':
        return this.dashboardsApi.getFinance(baseQuery).pipe(
          map((response) => ({
            rows: buildFinanceOperationRows(response),
            categories: response.categories,
          })),
        );
      case 'costs':
        return this.costsApi
          .getCurrent()
          .pipe(map((history) => ({ rows: buildCostRows(history), categories: [] })));
    }
  }
}

function uniqueStrings(values: ExplorerValue[]): string[] {
  const unique = new Set<string>();
  for (const value of values) {
    if (typeof value === 'string' && value.trim()) {
      unique.add(value);
    }
  }
  return [...unique];
}
