# Analytics Workspace Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Реализовать утверждённую концепцию MP Analytics Workspace в существующем Angular-приложении на реальных API: новую оболочку, шесть разделов, расширенную дизайн-систему, Обзор, Аналитику, Проводник данных, Отчёты, Сохранённые представления и обновлённые Настройки.

**Architecture:** Эволюция текущего standalone Angular 22 приложения (signals, OnPush, lazy routes) без новых npm-пакетов и без изменений backend. Токены расширяются в `web/design-tokens.json`; общие сервисы (`PreferencesService`, `SavedViewsService`) и shared-компоненты переиспользуются страницами. Все новые экраны строятся на существующих API-сервисах и форматтерах; ограничения API отражаются в UI честно.

**Tech Stack:** Angular 22, Angular Material 22, Chart.js 4, @angular/cdk 22, RxJS 7, Vitest + TestBed + jsdom, ESLint, Prettier, SCSS.

**Spec:** [docs/design/analytics-workspace-design.md](../../design/analytics-workspace-design.md)

## Global Constraints

- Backend, схема БД и расчёты метрик не меняются; ИИ не вычисляет бизнес-числа.
- Standalone-компоненты, signals, `OnPush`, lazy routes, functional guards/interceptors, без NgRx.
- Новые npm-пакеты не добавляются без необходимости; Chart.js/Angular Material/CDK уже есть.
- Токены — только через `web/design-tokens.json` и `npm run tokens:generate`; в SCSS нет raw hex/rgb и размерных литералов, кроме `1px`/`2px`, media-query и существующих исключений.
- Telegram Mini App сохраняется: `--tg-theme-*`, `colorScheme`/`themeChanged`, `BackButton`, safe-area, `start_param`; вне Telegram — standalone с системной темой.
- Русский UI, даты/время МСК, `ru-RU` форматирование, `tabular-nums` для чисел, минимальный текст 12px, touch-target 44px.
- WCAG 2.2 AA: контраст ≥4.5:1 текста и ≥3:1 контролов, видимый фокус, клавиатура, доступные имена, `aria-live`/`role="alert"`, таблицы-альтернативы графикам, `prefers-reduced-motion`.
- Ошибки API — существующий `problemTitle`; секреты/`initData`/JWT не логируются и не показываются.
- TDD: сначала падающий тест, затем минимальная реализация; красные тесты не остаются.
- Коммиты и push — только по явному разрешению пользователя; в этом плане шаги `Commit` не выполняются автоматически.
- Definition of Done: тесты, lint, format, build, визуальная проверка в браузере (1440/1280/1024/768/375, light/dark), документация (ADR/design-system/CHANGELOG).

## Review Focus

1. **Невалидный период / пустые данные** — новые Обзор и Аналитика не должны очищать последний валидный результат, блокировать экспорт и показывать ложные нули вместо empty/partial state.
2. **Повреждённые или чужие данные в localStorage** (Saved Views, Preferences) — сервис обязан восстановиться к дефолтам без падения приложения и не смешивать данные разных пользователей.
3. **Узкие экраны и оболочка** — на 375/768 нет горизонтального overflow, все разделы доступны через bottom nav + «Ещё»/drawer, BackButton Telegram возвращает на корректный раздел.
4. **Большие данные и мультисортировка в Проводнике** — смена фильтров/колонок/группировки сбрасывает страницу, не теряет строки, виртуальное окно и экспорт соответствуют отфильтрованному набору.
5. **Тема/плотность/форматы против Telegram и системной темы** — пользовательские предпочтения сохраняются, применяются к форматтерам и корню документа, но не ломают Telegram-override и контраст.

---

### Task 1: Расширение дизайн-токенов и документации

**Files:**
- Modify: `web/design-tokens.json`
- Regenerate: `web/src/design-tokens.css`
- Modify: `docs/design-system.md`

**Interfaces:**
- Produces CSS-переменные: `--color-surface-elevated`, `--color-overlay`, `--color-chart-compare`, `--color-chart-anomaly`, `--color-heatmap-low/mid/high`, `--type-display`, `--type-numeric-lg`, `--type-numeric`, `--type-numeric-sm`, `--type-tooltip`, `--layout-sidebar-collapsed`, `--layout-topbar-height`, `--layout-grid-gap`, `--layout-table-row-height`, `--layout-table-row-height-compact`, `--layout-drawer-width`, `--z-dropdown`, `--z-drawer`, `--z-dialog`, `--z-toast`, группы `--shell-*`, `--toolbar-*`, `--datagrid-*`, `--tabs-*`, `--drawer-*`, `--popover-*`, `--tooltip-*`, `--dialog-*`, `--toast-*`, `--skeleton-*`, `--empty-*`, `--saved-view-*`, `--command-*`, расширения `--kpi-*`, `--chart-*`, `--button-*`.
- Обновляет `--card-radius` → `var(--primitive-radius-lg)`, `--input-radius` → `var(--primitive-radius-sm)`, добавляет `--button-radius: var(--primitive-radius-sm)`.

- [ ] Добавить в `web/design-tokens.json` примитив `font.size.5xl = 2rem`, перечисленные semantic/component-токены по значениям из раздела 4.1 спецификации.
- [ ] Выполнить `cd web && npm run tokens:generate`; проверить `grep -E 'surface-elevated|type-numeric-lg|datagrid-row-height|shell-sidebar-bg' src/design-tokens.css`.
- [ ] Обновить `docs/design-system.md`: разделы «Цветовая система», «Типографика», «Пространство», «Компоненты» — новые токены, радиусы, компоненты Data Grid, Drawer, Popover, Tabs, Saved View, Command Palette.
- [ ] Проверить: `cd web && npm run format:check && npm run lint && npm test -- --watch=false && npm run build`.

### Task 2: PreferencesService и форматтеры

**Files:**
- Create: `web/src/app/core/preferences/preferences.service.ts`
- Create: `web/src/app/core/preferences/preferences.service.spec.ts`
- Modify: `web/src/app/shared/format/{money,count,decimal,percent,msk-date}.pipe.ts` и их spec-файлы
- Modify: `web/src/app/core/telegram/telegram.service.ts` (+ spec) при необходимости согласования темы

**Interfaces:**
- `type ThemePreference = 'system' | 'light' | 'dark'`
- `type DensityPreference = 'standard' | 'compact'`
- `type NumberFormatPreference = 'ru' | 'en'`
- `type DateFormatPreference = 'dd.MM.yyyy' | 'yyyy-MM-dd'`
- `interface UserPreferences { theme; density; sidebarCollapsed; numberFormat; dateFormat }`
- `PreferencesService`: readonly signals `theme`, `density`, `sidebarCollapsed`, `numberFormat`, `dateFormat`; `update(patch: Partial<UserPreferences>): void`; `reset(): void`; persistence key `mp-analytics.preferences.v1`; safe JSON load, ignored errors.
- Форматтеры получают опциональные опции из PreferencesService (через optional DI в pipe, `pure: false` для реактивности), но при `new MoneyPipe()`/`formatMoney(x)` без настроек поведение идентично текущему.

- [ ] Написать падающие тесты PreferencesService: дефолты; `update` сохраняет в localStorage и переживает пересоздание сервиса; повреждённый JSON → дефолты; `update({theme:'dark'})` выставляет `document.documentElement.dataset.theme='dark'`, `theme:'system'` убирает атрибут; `density` отражается в `dataset.density`.
- [ ] Написать падающие тесты форматтеров: `numberFormat:'en'` даёт `1,234.56`, `numberFormat:'ru'` — `1 234,56`; `dateFormat:'yyyy-MM-dd'` для `27.12.2026` даёт `2026-12-27`; дефолтные тесты существующих pipe остаются зелёными.
- [ ] Реализовать `PreferencesService` и адаптировать pipes/функции; согласовать `TelegramService`: если задан override темы, `applyTheme` не перетирает его (добавить тест в `telegram.service.spec.ts`).
- [ ] Проверить: `cd web && npm test -- --watch=false`.

### Task 3: Shared-компоненты: Sparkline, BarChart, DetailDrawer

**Files:**
- Create: `web/src/app/shared/chart/sparkline.ts` (+ spec)
- Create: `web/src/app/shared/chart/bar-chart.ts` (+ spec)
- Modify: `web/src/app/shared/chart/chart-factory.ts` (+ spec), `web/src/app/shared/chart/line-chart.ts` (+ spec)
- Create: `web/src/app/shared/layout/detail-drawer.ts` (+ spec)

**Interfaces:**
- `Sparkline`: inputs `values: (number | null)[]`, `tone?: 'accent'|'positive'|'negative'`, `ariaLabel?: string`; inline SVG, `role="img"` c aria-label или `aria-hidden` если декоративный; пустые значения пропускаются.
- `BarChart`: inputs `labels: string[]`, `datasets: LineChartDatasetInput[]`, `horizontal?: boolean`, `stacked?: boolean`, `ariaLabel: string`, `valueFormat?: ChartValueFormat`; рендерит canvas Chart.js (BarController/BarElement регистрируются в ChartFactory), fallback-таблица значений как в LineChart, пустое состояние.
- Расширить `LineChartDatasetInput` полями `fill?: boolean`, `borderDash?: number[]`; `LineChart` передаёт их в Chart.js (area и сравнение пунктиром).
- `DetailDrawer`: inputs `open: boolean`, `title: string`, `subtitle?: string`; output `closed`; overlay, `role="dialog" aria-modal="true"`, `aria-labelledby`, кнопка закрытия, Esc, возврат фокуса, проекция контента.

- [ ] Тесты Sparkline: рендер polyline для `[1,2,3]`, пропуск null, доступное имя, пустой массив → пустое состояние.
- [ ] Тесты BarChart: создание графика с `ChartFactory.createBar` (mock), обновление данных, fallback-таблица, `horizontal` → `indexAxis: 'y'`, `stacked` → stacked scales, тема.
- [ ] Тесты LineChart: `fill` и `borderDash` попадают в dataset; существующие тесты зелёные.
- [ ] Тесты DetailDrawer: открытие/закрытие по кнопке и Esc, `aria-modal`, focus на заголовке/кнопке закрытия, возврат фокуса на trigger.
- [ ] Реализовать компоненты минимально под тесты; проверить полный прогон.

### Task 4: SavedViewsService, SaveViewButton и модальные формы

**Files:**
- Create: `web/src/app/core/saved-views/saved-views.service.ts` (+ spec)
- Create: `web/src/app/shared/saved-views/save-view-button.ts` (+ spec)
- Create: `web/src/app/shared/saved-views/saved-view-dialog.ts` (+ spec) — общая форма имени/описания/избранного для создания и переименования

**Interfaces:**
- `SavedViewSection = 'overview' | 'analytics' | 'explorer'`
- `SavedView` (поля из спецификации 6.5); `SavedViewsService`: signals `views`, computed `favorites`; `create(input: Omit<SavedView,'id'|'createdAt'|'updatedAt'|'ownerId'>): SavedView`; `update(id, patch: Partial<SavedView>): void`; `duplicate(id): SavedView | null`; `remove(id): void`; `toggleFavorite(id): void`; `reloadForOwner()`.
- Storage key `mp-analytics.saved-views.v1.<userId>`; ownerId из `TokenStore.user()?.id ?? 'local'`; валидация записей, игнор битых, лимит записей 100.
- `SaveViewButton`: inputs `section`, `route`, `queryParams`, `dataset?`, `metricIds?`, `groupBy?`, `chartType?`; кнопка «Сохранить представление» открывает `SavedViewDialog`; после сохранения показывает `role="status"` «Представление сохранено» и ссылку на `/views`.

- [ ] Тесты сервиса: create/update/duplicate/remove/toggleFavorite; localStorage переживает пересоздание; битый JSON и невалидные записи игнорируются; ключ зависит от пользователя; duplicate получает суффикс имени и новый id.
- [ ] Тесты SaveViewButton: открытие диалога, обязательное имя, сохранение с queryParams/section, success-сообщение, Esc/отмена.
- [ ] Реализовать сервис и компоненты; проверить `npm test`.

### Task 5: Новая оболочка, маршруты, Command Palette и уведомления

**Files:**
- Modify: `web/src/app/app.routes.ts` (+ spec)
- Modify: `web/src/app/layout/shell/shell.{ts,html,scss}` (+ spec)
- Create: `web/src/app/layout/command-palette/command-palette.{ts,html,scss}` (+ spec)
- Create: `web/src/app/layout/notifications/notifications-panel.{ts,html,scss}` (+ spec)
- Create: `web/src/app/core/api/metrics-api.service.ts` (+ spec) для `GET /api/v1/metrics`

**Interfaces:**
- Маршруты: `/overview`, `/analytics`, `/analytics/{assortment,stocks,ads,funnel,reviews,search,finance,supplies,prices}`, `/explorer`, `/reports`, `/views`, `/costs`, `/ai`, `/settings`; редиректы `/summary`→`/overview`, `/dashboards`→`/analytics`, старые `/assortment`, `/stocks`, `/ads`, `/dashboards/*` → канонические `/analytics/*`.
- `START_PARAM_ROUTES`: `summary`→`/overview`, `dashboards`→`/analytics`, `assortment`→`/analytics/assortment`, и т.д.; неизвестные значения игнорируются.
- Shell: группы sidebar («Мониторинг», «Анализ», «Данные»), раскрываемая группа «Аналитика», избранные представления из `SavedViewsService.favorites` (до 5), пункты «Себестоимость» и «ИИ-ассистент», кнопка сворачивания (сохранение в `PreferencesService.sidebarCollapsed`), topbar (breadcrumbs, кнопка поиска + `Ctrl/⌘K`, workspace-меню, уведомления, профиль-меню), mobile bottom nav (Обзор, Аналитика, Проводник, Отчёты, Ещё) + drawer «Ещё» (Saved Views, Себестоимость, ИИ, Настройки).
- `CommandPalette`: открывается кнопкой/шорткатом; поиск по навигации, действиям, saved views и метрикам (после открытия загружает `/api/v1/metrics`, ошибку игнорирует); `role="dialog"`, combobox/listbox, стрелки/Enter/Esc.
- `NotificationsPanel`: монтируется лениво при открытии, грузит `AlertsApi.listEvents(8)`, показывает loading/empty/error/list; ссылки ведут на `/settings?section=alerts`.
- Breadcrumbs: карта путей → массив `{label, link?}`; `<nav aria-label="Хлебные крошки">`, последний пункт без ссылки.

- [ ] Обновить `app.routes.spec.ts`: редиректы старых путей, загрузка новых страниц (заглушки или реальные компоненты), сохранение `/reports` deep-link теста.
- [ ] Переписать `shell.spec.ts` под новую навигацию: группы/подписи/активные состояния/BackButton/start_param; collapsed sidebar; mobile «Ещё»; breadcrumbs; Ctrl+K открывает palette; workspace/profile меню доступны.
- [ ] Написать тесты `MetricsApi` и `CommandPalette` (фильтрация, выбор маршрута, Esc, ошибка загрузки метрик) и `NotificationsPanel` (loading/empty/error/list, ссылка).
- [ ] Реализовать маршруты, shell и компоненты; поддерживать существующие тесты BackButton; проверить `npm test`.

### Task 6: Обзор (Overview)

**Files:**
- Modify: `web/src/app/features/summary/summary-page.{ts,html,scss}` (+ spec)
- Create/Modify: `web/src/app/features/summary/overview-insights.ts` (+ spec) — чистые функции расчёта sparkline-серий, дельт, важных изменений

**Interfaces:**
- `/overview` использует `SummaryPage`; H1 «Обзор», описание, «Данные обновлены: …».
- `buildKpiCards(summary): KpiCardModel[]`: 6 KPI (GMV заказанный, GMV выкупленный, Валовая прибыль, Заказы, Средний чек, COGS) с `value`, `deltaAbs`, `deltaPercent`, `sparkline: (number|null)[]`, `formula`, `tone`, `partial`.
- `detectImportantChanges(summary): ImportantChange[]`: детерминированные сигналы (|Δ%| ≥ 15% по ключевым метрикам, COGS incomplete, `notAvailable`, нулевые продажи); без LLM.
- Hydration query params `from`, `to`, `marketplace` из `ActivatedRoute`; chips активных фильтров (маркетплейс/период) + сброс; SaveViewButton (`section: 'overview'`, `route: '/overview'`); экспорт XLSX сохраняется; AI-кнопка сохраняется.

- [ ] Тесты чистых функций: KPI-серии для всех 6 метрик (включая averageCheck из `gmvOrdered/orders`), дельты, важные изменения (порог, COGS, notAvailable, пустые данные), форматирование.
- [ ] Тесты SummaryPage: заголовок «Обзор», sparkline в KPI-карточках, дельты/тон, панель «Важные изменения», hydration из query params, сохранение последней сводки при невалидном периоде (существующий тест сохраняется), SaveViewButton/AI/экспорт.
- [ ] Обновить шаблон/стили: PageHeader, filter chips, KPI-карточки с Sparkline и tooltip-триггерами формул, панель изменений, график динамики, сравнение итогов, категории (BarChart/horizontal + таблица), таблицы, пустые/partial/error состояния; мобильная адаптация.
- [ ] Проверить `npm test` и обновить старые ожидания «Сводка» → «Обзор» только там, где изменился UI.

### Task 7: Аналитика (конструктор) и шаблоны

**Files:**
- Create: `web/src/app/features/analytics/analytics-page.{ts,html,scss}`
- Create: `web/src/app/features/analytics/analytics-model.ts` (+ spec) — метрики, агрегация по времени, разбивки, сравнение, сериализация query params
- Create: `web/src/app/features/analytics/analytics-page.spec.ts`
- Modify: `web/src/app/app.routes.ts` (canonical `/analytics/*` routes для существующих компонентов)

**Interfaces:**
- `AnalyticsMetricKey = 'gmvOrdered'|'gmvBought'|'grossProfit'|'grossMarginPercent'|'orders'|'buyouts'|'cancellations'|'returns'|'averageCheck'|'cogs'`; `AnalyticsGroupBy = 'day'|'week'|'month'|'category'|'marketplace'|'sku'`; `AnalyticsChartType = 'line'|'area'|'bar'|'horizontalBar'|'stackedBar'`.
- `aggregateSeries(series, metric, groupBy)`; `buildBreakdown(summary, metric, groupBy)`; `buildComparison(...)`; `availableChartTypes(groupBy)`; `parseAnalyticsQuery(params)` / `toAnalyticsQuery(state)`.
- Компонент: config rail (источник «P&L и продажи», показатель, второй показатель, период, маркетплейс, сравнение с предыдущим периодом, группировка, тип графика), KPI-сводка выбранного показателя с дельтой, chart panel (LineChart/BarChart + fallback-таблица), таблица разбивки с сортировкой и drill-down через `DetailDrawer` (ссылка «Открыть в Проводнике»), экспорт XLSX через `ReportsApi.create`, SaveViewButton (`section:'analytics'`), breadcrumb в topbar, состояния loading/empty/no-results/error/partial.
- При сравнении с предыдущим периодом выполняется отдельный запрос `SummaryApi.getSummary` за предыдущий равный период (если `compare` включён); ошибка предыдущего запроса не ломает текущий график.

- [ ] Тесты `analytics-model`: агрегация day/week/month (суммы, margin ratio, averageCheck), разбивки category/marketplace/sku, сортировка, сравнение, parse/serialize query params, совместимость типов графиков.
- [ ] Тесты `AnalyticsPage`: загрузка current summary, переключение метрики/группировки/типа графика, сравнение (два запроса), drill-down drawer, сохранение представления, экспорт, невалидный период блокирует запрос/экспорт с ошибкой, hydration query params.
- [ ] Реализовать страницу; добавить canonical-маршруты шаблонов на существующие компоненты; проверить, что старые URL работают.

### Task 8: Проводник данных (Data Explorer)

**Files:**
- Create: `web/src/app/features/explorer/explorer-model.ts` (+ spec) — datasets, columns, flatten, filter, multi-sort, group, paginate/virtual window, CSV
- Create: `web/src/app/features/explorer/explorer-page.{ts,html,scss}` (+ spec)

**Interfaces:**
- `ExplorerDatasetId = 'sku'|'assortment'|'stocks'|'finance-operations'|'costs'`; `ExplorerColumn { key, label, kind, getValue }`; `ExplorerRow = Record<string, string|number|boolean|null|undefined>`.
- Pure functions: `applySearch(rows, search, columns)`, `applyColumnFilters(rows, filters)`, `applySort(rows, sortRules, columns)` (multi-sort, стабильная сортировка), `groupRows(rows, groupKey, columns)` (group header + count + summary), `paginate(rows, page, size)`, `virtualWindow(rows, scrollTop, viewportHeight, rowHeight, overscan)`, `toCsv(rows, columns)`.
- Page: dataset select; period + marketplace + category + поиск; чипы активных фильтров/сброс; тулбар (колонки, группировка, плотность, экспорт CSV); CSS-grid Data Grid (sticky header, pinned first column, resize колонок мышью, сортировка кликом/Shift+клик, скрытие/порядок колонок, group rows, virtual window, pagination 50/100/250, выбор строки → DetailDrawer); loading/empty/no-results/error; hydration query params; SaveViewButton (`section:'explorer'`).
- Данные: `SummaryApi.getSummary` (`bySku`), `DashboardsApi.getAssortment` (`bySku`), `DashboardsApi.getStocks` (`bySku`), `DashboardsApi.getFinance` (`operations`), `CostsApi.getCurrent()`.

- [ ] Тесты `explorer-model`: датасеты/колонки для всех 5 источников, поиск, фильтры, мультисортировка (asc/desc, пустые в конце), группировка с count+summary, пагинация, virtual window (границы/overscan), CSV-экранирование (кавычки, запятые, переносы).
- [ ] Тесты `ExplorerPage`: загрузка каждого dataset, переключение фильтров сбрасывает страницу, сортировка и Shift-мультисортировка, скрытие/закрепление/изменение ширины колонок, группировка, клик по строке открывает drawer, экспорт вызывает download с CSV, empty/no-results/error, hydration query params.
- [ ] Реализовать модель и страницу; проверить в тестах и в браузере на больших данных.

### Task 9: Отчёты — поиск, фильтры, дублирование, детали

**Files:**
- Modify: `web/src/app/features/reports/reports-page.{ts,html,scss}` (+ spec)
- Reuse: `DetailDrawer`

**Interfaces:**
- Signals `historySearch`, `historyStatus` (`'' | ReportStatus`), `historyType` (`'' | ReportType`), `selectedReport`; `filteredReports = computed(...)`; `duplicateReport(report)` предзаполняет форму (тип, период, marketplace, category/sku/warehouse/campaign), скроллит к форме и фокусирует первое поле/кнопку; `openDetails(report)` открывает `DetailDrawer`.
- Существующие селекторы/сценарии создания, polling, скачивания и deep-link сохраняются.

- [ ] Тесты: поиск по типу/автору/файлу, фильтр по статусу/типу, пустой результат с кнопкой сброса, «Дублировать» заполняет форму и не создаёт отчёт сразу, «Детали» открывает drawer с полными метаданными, существующие тесты отчётов зелёные.
- [ ] Реализовать минимальные изменения шаблона/TS/SCSS; проверить полный прогон отчётов.

### Task 10: Сохранённые представления (страница `/views`)

**Files:**
- Create: `web/src/app/features/saved-views/saved-views-page.{ts,html,scss}` (+ spec)
- Route `/views` в `app.routes.ts`

**Interfaces:**
- Страница использует `SavedViewsService` и `SavedViewDialog`: поиск, фильтр по разделу (`all|overview|analytics|explorer`), фильтр «Только избранные», сортировка `updated|name`; карточки с названием, описанием, badge раздела, chips параметров, метаданными, star, кнопками «Открыть», «Дублировать», «Переименовать», «Удалить» (с подтверждением); empty state с переходами в разделы.

- [ ] Тесты: отображение сохранённых, поиск/фильтры/сортировка, favorite toggle, открытие (Router.navigate с queryParams), дублирование, переименование, удаление с подтверждением, empty state, ссылка из sidebar favorites.
- [ ] Реализовать страницу; проверить, что `SaveViewButton` из Overview/Analytics/Explorer появляется в списке.

### Task 11: Настройки — внешний вид, форматы, рабочее пространство

**Files:**
- Modify: `web/src/app/features/settings/settings-page.{ts,html,scss}` (+ spec)
- Reuse: `PreferencesService`, форматтеры

**Interfaces:**
- Внутренняя навигация по секциям: `appearance`, `formats`, `workspace`, `connections`, `sync`, `alerts`; ссылки/кнопки с `RouterLink`/query param `section`; `id` на секциях (`settings-appearance`, и т.д.).
- Секция «Внешний вид»: тема (`system/light/dark`), плотность (`standard/compact`), sidebar по умолчанию (collapsed) → `PreferencesService.update`.
- Секция «Форматы данных»: `numberFormat` (`ru/en`), `dateFormat` (`dd.MM.yyyy/yyyy-MM-dd`), пояснение МСК; preview отформатированных значения.
- Секция «Рабочее пространство»: название `MP Analytics`, пользователь из `TokenStore`, часовой пояс МСК (UTC+3), валюта ₽, статусы маркетплейсов (из существующих статусов WB/Ozon), ссылка на подключения/синхронизацию.

- [ ] Тесты: секции и навигация доступны; изменение темы/плотности/форматов/сворачивания сохраняется в `PreferencesService` и localStorage; preview меняется; существующие тесты настроек (подключения, синхронизация, алерты) остаются зелёными.
- [ ] Реализовать секции, стили (включая desktop-сетку и мобильный accordion/tabs), обновить `settings-page.spec.ts`.

### Task 12: Документация, визуальная проверка и финальный контроль

**Files:**
- Create: `docs/adr/0019-analytics-workspace.md`, запись в `docs/adr/README.md`
- Modify: `docs/design-system.md`, `CHANGELOG.md`, при необходимости `docs/PLAN.md` (только с записью истории и ADR)

- [ ] Запустить `./scripts/dev-up.sh`, проверить Playwright/DOM/Accessibility Tree/скриншоты на 1440, 1280, 1024, 768, 375 в светлой и тёмной теме: Overview, Analytics, Data Explorer, Reports, Saved Views, Settings, доменные шаблоны, AI/Costs; отсутствие horizontal overflow, корректный sidebar collapse/drawer, консоль без ошибок/предупреждений (кроме dev-режима), клавиатурная навигация и контраст.
- [ ] Исправить найденные проблемы; повторно прогнать проверки.
- [ ] Выполнить `cd web && npm run format:check && npm run lint && npm test -- --watch=false && npm run build`, а также `dotnet test backend/MpAnalytics.sln -c Release --no-build` при доступности (backend не менялся).
- [ ] Обновить CHANGELOG, ADR 0019 и `docs/design-system.md`; для `docs/PLAN.md` при расхождении FR-11 — только ADR + запись в истории изменений.
- [ ] Остановить dev-стенд, вынести артефакты Playwright из репозитория, показать пользователю итог и незакоммиченные изменения.
