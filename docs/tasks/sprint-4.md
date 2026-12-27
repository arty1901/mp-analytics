# Sprint 4 Implementation Plan — Telegram Mini App v1

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** выполнено; ветка `feat/sprint-4-mini-app`. Итог — в
`CHANGELOG.md`, решения — в ADR 0007.

**Goal:** Telegram Mini App v1 на Angular 22: автоматический вход по `initData`
→ JWT в памяти с тихой переавторизацией по 401, тема Telegram (светлая/тёмная,
`themeChanged`), hash-роутинг с lazy-экранами и нижней навигацией, `BackButton`,
safe area, deep-link через `start_param`, экраны «Сводка» (фильтры периода и
маркетплейса, KPI/P&L, график по дням, разбивки по маркетплейсам/SKU/
категориям, предупреждение о неполной COGS, экспорт XLSX), «Отчёты» (создание
summary-отчёта, история, polling активных job'ов, presigned-скачивание) и
«Настройки» (токен WB, креды Ozon, статус синхронизации и ручной запуск WB/Ozon).
Результат спринта — Mini App открывается в Telegram и работает с реальным API
спринтов 0–3.

**Architecture:** Angular 22 standalone-компоненты, signals, `OnPush`, lazy
`loadComponent`, функциональные `CanActivateFn` и `HttpInterceptorFn`, без NgRx.
`core/` — Telegram SDK + тема + `BackButton`, `TokenStore` + `AuthService` +
интерцептор/guard, типизированные API-сервисы (`SummaryApi`, `ReportsApi`,
`SettingsApi`); `shared/` — пайпы форматирования (`ru-RU`, МСК, ₽), период-
селектор, Chart.js-обёртка (`ChartFactory` + `LineChart`); `layout/` — shell с
нижней навигацией и обработкой `BackButton`/`start_param`; `features/` —
`summary`, `reports`, `settings`, `access-denied`. Бэкенд спринтов 0–3 уже
предоставляет все нужные эндпоинты (`/auth/telegram`, `/me`,
`/dashboard/summary`, `/reports`, `/settings/wb/token`,
`/settings/ozon/credentials`, `/sync`, `/sync/status`); новых API и миграций в
спринте 4 не требуется. `initData`, JWT и секреты хранятся только в памяти
(никаких `localStorage`/`sessionStorage`, логов и query-параметров).

**Tech Stack:** Angular 22.3, Angular Material 22.3, RxJS 7.8,
Chart.js 4.6, TypeScript 6 (strict), Vitest 5 + jsdom, ESLint 10 +
angular-eslint, Prettier 3.

**Spec:** `docs/PLAN.md` (v1.1), FR-1.4, FR-1.6, FR-9.3, FR-11.1–11.4, FR-11.6,
разделы 2, 8.2, 8.4, 11, 12.4; ADR 0003, ADR 0006.

## Global Constraints

- Angular: standalone-компоненты, signals, `ChangeDetectionStrategy.OnPush`,
  lazy-маршруты (`loadComponent`), функциональные guard/interceptor, без NgRx и
  без хранения состояния в localStorage/sessionStorage. Строгий TypeScript
  (`strict`, `noPropertyAccessFromIndexSignature`, `strictTemplates`), ESLint и
  Prettier (`printWidth: 100`, одинарные кавычки) — зелёные.
- Вне Telegram (`window.Telegram?.WebApp` отсутствует или `initData` пуст) —
  заглушка «Откройте приложение через Telegram», `router-outlet` не рендерится
  (FR-1.6, FR-11.6).
- Auth-поток: `POST /api/v1/auth/telegram` с `{ initData }` →
  `{ accessToken, expiresAt, user }`. JWT хранится только в памяти
  (`TokenStore`), прикрепляется `Authorization: Bearer` интерцептором к
  `/api/v1/*` (кроме `/auth/*`). На 401 (кроме `/auth/*` и повторного запроса)
  — один single-flight повторный вход по `initData` и один retry исходного
  запроса; если переавторизация не удалась — очистка сессии и переход на
  `/error` («Нет доступа»). Циклов ретраев и утечек `initData`/JWT в логи и URL
  нет. `CanActivateFn` пускает к shell только после успешного входа, иначе —
  `/error`. 401/403 от `initData` (не в allowlist, поддельный/просроченный)
  показывают понятный экран с кнопкой «Повторить».
- Тема Telegram: `themeParams` (`--tg-theme-bg-color`, `--tg-theme-text-color`,
  `--tg-theme-hint-color`, `--tg-theme-button-color`,
  `--tg-theme-button-text-color`, `--tg-theme-secondary-bg-color`,
  `--tg-theme-section-bg-color`, `--tg-theme-header-bg-color`, `--tg-theme-link-color`,
  `--tg-theme-accent-text-color`, `--tg-theme-destructive-text-color` и др.)
  применяются к CSS-переменным `--tg-theme-*` на `document.documentElement`;
  `colorScheme` (`light`/`dark`) — к `data-theme` и `style.colorScheme`; событие
  `themeChanged` обновляет тему на лету (FR-11.4). Material 3 использует
  `color-scheme`, фолбэки — системные токены Material. Тёмная/светлая тема
  проверяется в браузере.
- UI/UX: мобильный first, safe area
  (`env(safe-area-inset-top/bottom)`), нижняя навигация «Сводка / Отчёты /
  Настройки», `BackButton` Telegram показывается на `/reports` и `/settings`,
  скрывается на `/summary`, клик ведёт на `/summary`; deep-link
  `initDataUnsafe.start_param` (`summary`/`reports`/`settings` или
  `report_<дней>`?) — поддерживать значения `summary`, `reports`, `settings`
  после входа; неизвестные игнорируются. Русский язык, МСК, RUB, суммы с
  разделителями тысяч (`1 234 567,50 ₽`) и проценты с запятой (`60,00%`);
  даты `дд.мм.гггг`, время UTC от API отображается в МСК (UTC+3) как
  `дд.мм.гггг чч:мм`.
- Экраны работают только с существующими API спринтов 0–3 и не вычисляют
  бизнес-метрики сами (агрегаты и `cogsComplete`/`unitsWithoutCost` приходят с
  бэкенда; фронтенд форматирует и показывает). Все запросы — относительные
  (`/api/v1/...`), в dev проксируются `web/proxy.conf.json` на
  `http://localhost:5080`. Ошибки — `ProblemDetails` (`title` показывается
  пользователю, fallback — «Не удалось выполнить запрос. Попробуйте ещё раз.»);
  секреты (токен WB, ключи Ozon) не логируются и очищаются из полей после
  успешного сохранения/удаления.
- «Сводка»: период по умолчанию — последние 30 дней включая сегодня МСК
  (`from = сегодня − 29`, `to = сегодня`), пресеты 7/30/90 дней + ручной выбор
  дат (`input type="date"`, валидация `from <= to` на клиенте, без запроса при
  невалидном диапазоне); фильтр маркетплейса: Все / WB / Ozon. Показываются
  текущие и предыдущие значения, изменения в %, график по дням (Chart.js:
  GMV заказанный/выкупленный и валовая прибыль), разбивка по маркетплейсам,
  топ SKU (до 20 строк, порядок бэкенда), категории, предупреждение о неполной
  COGS при `unitsWithoutCost > 0`, блок недоступных метрик (`notAvailable`).
  Кнопка «Скачать XLSX» создаёт отчёт `{ type: "summary", marketplace?,
  dateFrom, dateTo }` для текущих фильтров и переходит на «Отчёты».
- «Отчёты»: форма создания (период-селектор по умолчанию 30 дней, маркетплейс
  Все/WB/Ozon,submit → `POST /api/v1/reports`, тип `summary`), список
  `GET /api/v1/reports` (последние 50): статус (`queued`, `running`,
  `succeeded`, `failed`, `expired`), период, маркетплейс, имя файла, размер,
  время создания/готовности (МСК), ошибка (`error`) и признак доставки в чат
  (`deliveredAt`), кнопка «Скачать» (ссылка на `downloadUrl` в новой вкладке)
  только при наличии presigned URL. Пока в списке есть `queued`/`running`,
  список опрашивается каждые 1.5 с; таймер очищается при destroy и когда
  активных job'ов не осталось.
- «Настройки»: WB-токен (`GET/PUT/DELETE /api/v1/settings/wb/token`) —
  статус (`configured`, `isActive`, `updatedAt`), поле токена (тип password,
  очищается после сохранения), сохранение/удаление с inline-подтверждением;
  Ozon-креды (`GET/PUT/DELETE /api/v1/settings/ozon/credentials`) — статус
  (`configured`, `isActive`, `hasPerformanceKey`, `updatedAt`), поля
  `Client-Id`, `Api-Key`, опциональный `PerformanceApiKey`, сохранение/удаление
  с inline-подтверждением; синхронизация — для WB и Ozon `GET
  /api/v1/sync/status?marketplace=wb|ozon` (аккаунт, последний/активный запуск,
  счётчики, свежесть данных) и кнопки «Полная синхронизация» / «Заказы и
  остатки» (`POST /api/v1/sync` `{ type, marketplace }`), обновление статуса и
  polling при активном запуске. Ошибки бэкенда (например, «Токен Wildberries
  отклонён», «Ozon не настроен», «Синхронизация уже выполняется») показываются
  рядом с соответствующей формой.
- Зависимости: единственный новый npm-пакет — `chart.js` (версия фиксируется в
  `web/package.json` и `web/package-lock.json`, импорт tree-shakeable из
  `chart.js` в `ChartFactory`, график — только в lazy-чанке «Сводки»). Новых
  backend-пакетов и миграций нет.
- Тесты: Vitest + Angular TestBed, HTTP — `provideHttpClient` +
  `provideHttpClientTesting` (`HttpTestingController`); Chart.js в тестах
  подменяется через `ChartFactory`/токен, таймеры polling — `vi.useFakeTimers()`;
  каждый компонент/сервис/пайп покрывается spec-файлом. TDD: сначала падающий
  тест, затем реализация; каждая задача заканчивается зелёными
  `npm run lint`, `npm run format:check`, `npm test -- --watch=false`,
  `npm run build` и отдельным коммитом.
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека.

## Review Focus

1. Auth: `initData`/JWT не попадают в `localStorage`, `sessionStorage`, логи и
   URL; single-flight переавторизация не запускает шторм запросов; 401 на
   `/auth/telegram` не зацикливает интерцептор; после неудачной
   переавторизации сессия очищается и открывается `/error`; guard не пускает
   на защищённые маршруты без токена; `/auth/dev` фронтендом не используется.
2. Тема/навигация: `themeChanged` обновляет `data-theme`, `colorScheme` и
   CSS-переменные без перезагрузки; `BackButton` показывается/скрывается по
   маршруту и корректно снимает обработчик; `start_param` ведёт на нужный экран;
   safe area не перекрывает нижнюю навигацию; вне Telegram — заглушка.
3. Сводка: период по умолчанию ровно 30 дней МСК, пресеты 7/30/90, ручные даты
   с валидацией; смена фильтров отменяет устаревший запрос (switchMap);
   неполная COGS и недоступные метрики явно видны; экспорт передаёт текущие
   фильтры и переводит на «Отчёты»; нулевые/пустые данные не ломают UI;
   график уничтожается при destroy.
4. Отчёты: создание шлёт корректный payload и обновляет список; polling
   останавливается при отсутствии активных job'ов и очищается при уходе со
   страницы; ссылка скачивания только при `downloadUrl`; ошибки создания
   показываются.
5. Настройки: токены/ключи не возвращаются из API и очищаются из полей;
   удаление требует подтверждения; ошибки 400/409/502 показываются текстом
   `ProblemDetails`; ручной запуск синхронизации передаёт правильные `type` и
   `marketplace`, статус обновляется.
6. Качество: строгий TS/шаблоны, OnPush, нет утечек подписок/таймеров/чартов,
   форматирование денег/процентов/дат стабильно (включая отрицательные значения
   и `null`), доступность (labels/aria, размеры кнопок), адаптив 360–720px.

## Tasks

### Task 1: Frontend Foundation — Telegram Theme, Auth Flow, Routing and Shell

**Files:**
- Modify: `web/src/app/core/telegram/telegram-web-app.ts`,
  `web/src/app/core/telegram/telegram.service.ts`
- Create: `web/src/app/core/auth/{token-store,auth.service,auth.interceptor,auth.guard}.ts`
- Create: `web/src/app/core/http/problem-details.ts`
- Create: `web/src/app/layout/shell/{shell.ts,shell.html,shell.scss,shell.spec.ts}`
- Create: `web/src/app/features/access-denied/{access-denied-page.ts,access-denied-page.html,access-denied-page.scss,access-denied-page.spec.ts}`
- Modify: `web/src/app/app.config.ts`, `web/src/app/app.routes.ts`,
  `web/src/app/app.ts`, `web/src/app/app.html`, `web/src/app/app.scss`,
  `web/src/styles.scss`
- Modify/Create tests: `web/src/app/app.spec.ts`,
  `web/src/app/core/telegram/telegram.service.spec.ts`,
  `web/src/app/core/auth/{token-store,auth.service,auth.interceptor,auth.guard}.spec.ts`

**Interfaces:**
- `TelegramWebApp` расширяется опциональными полями: `colorScheme?: 'light' | 'dark'`,
  `themeParams?: Record<string, string>`,
  `initDataUnsafe?: { start_param?: string }`,
  `BackButton?: { show(): void; hide(): void; onClick(cb: () => void): void; offClick(cb: () => void): void }`,
  `setHeaderColor?(color: string): void`, `setBackgroundColor?(color: string): void`,
  `disableVerticalSwipes?(): void`, `onEvent?(event: string, handler: () => void): void`,
  `offEvent?(event: string, handler: () => void): void`.
- `TelegramService`: `isMiniApp` (signal), `initData` (string), `colorScheme`
  (signal `'light' | 'dark'`), `startParam` (string | null); в конструкторе:
  `ready()`, `expand()`, применение `themeParams`→CSS-переменные
  `--tg-theme-*` (маппинг snake_case→kebab-case), `data-theme` и
  `document.documentElement.style.colorScheme`, подписка на `themeChanged`;
  `showBackButton(handler: () => void): void` / `hideBackButton(): void`
  (`BackButton.onClick` регистрируется один раз, `show`/`hide` вызывают SDK).
- `TokenStore` (`providedIn: 'root'`): signals `token`, `expiresAt`, `user`;
  `setSession(AuthTokenResponse)`, `clear()`, `hasValidSession(now?: number)`.
- `AuthService`: `ensureAuthenticated(): Observable<boolean>` (если валидная
  сессия — `of(true)`; без Mini App — `of(false)`; иначе `signIn()` с
  `map/catchError`), `signIn(): Observable<AuthTokenResponse>` (single-flight
  через `shareReplay` + сброс pending), `reauthenticate(): Observable<string>`
  (новый вход, возвращает `accessToken`), `signOut()`. `POST /api/v1/auth/telegram`
  с `{ initData: telegram.initData }`; ошибка входа очищает `TokenStore`.
- `authInterceptor: HttpInterceptorFn`: пропускает `/api/v1/auth/*`; добавляет
  `Authorization: Bearer <token>`, если токен есть; при 401 на не-auth запрос
  (и не повторный — `HttpContextToken` `SKIP_REAUTH`) вызывает
  `injector.get(AuthService).reauthenticate()`, повторяет исходный запрос с
  новым токеном, при неудаче очищает сессию, переходит на `/error` и
  пробрасывает ошибку. Инъекция `AuthService`/`Router` — лениво через
  `Injector` внутри обработчика (избегаем циклической зависимости с
  `HttpClient`).
- `authGuard: CanActivateFn`: `authService.ensureAuthenticated()` →
  `true` или `router.createUrlTree(['/error'])`.
- `problemTitle(error: unknown): string` — достаёт `error.error.title` из
  `HttpErrorResponse` (ProblemDetails), иначе fallback.
- `Shell` (lazy): шапка «MP Analytics» + имя пользователя, нижняя навигация
  `routerLink` на `/summary`, `/reports`, `/settings` с `routerLinkActive`,
  `<router-outlet />`; на `NavigationEnd` показывает/скрывает `BackButton`
  (скрыт на `/summary`, на остальных — клик ведёт на `/summary`), обрабатывает
  `start_param` (`summary`/`reports`/`settings`) один раз; safe-area отступы.
- Маршруты: `/error` → `AccessDeniedPage`; shell с `canActivate: [authGuard]`
  и детьми `summary`, `reports`, `settings` (lazy `loadComponent`, title
  `... — MP Analytics`), `''` → redirect `summary`, `**` → redirect `summary`.
- `app.config.ts`: `provideHttpClient(withInterceptors([authInterceptor]))`,
  `provideAnimationsAsync()` (если требуется Material), hash-роутинг.

**Тесты:**
- `TelegramService`: тема применяется из `themeParams`/`colorScheme`,
  `themeChanged` обновляет `data-theme`/переменные; `BackButton` show/hide и
  вызов обработчика; `startParam` из `initDataUnsafe`; существующие тесты
  заглушки вне Telegram и инициализации сохранены.
- `TokenStore`: установка/очистка/срок действия.
- `AuthService`: успешный вход шлёт `{ initData }` и сохраняет сессию;
  повторные вызовы во время запроса используют один HTTP-запрос (single-flight);
  ошибка очищает сессию; `ensureAuthenticated` без Mini App → `false` без HTTP.
- `authInterceptor`: добавляет Bearer; не добавляет для `/auth/telegram`;
  на 401 делает re-auth и повторяет запрос с новым токеном; при ошибке re-auth
  очищает сессию и редиректит на `/error`; повторный 401 не зацикливается.
- `authGuard`: валидная сессия → `true`; ошибка входа → `UrlTree /error`.
- `Shell`: рендерит ссылки навигации и имя пользователя; BackButton
  показывается на `/reports` и скрывается на `/summary`; `start_param=reports`
  приводит на `/reports`; `AccessDeniedPage` показывает сообщение и кнопку
  «Повторить».
- `App`: вне Telegram — заглушка; внутри — router-outlet.

- [x] **Step 1: Write failing tests for Telegram theme/BackButton, TokenStore, AuthService, interceptor, guard and shell**
- [x] **Step 2: Implement Telegram extensions, TokenStore, AuthService, interceptor, guard and error page; green**
- [x] **Step 3: Implement shell, routing, app config and theme styles; update App tests; green**
- [x] **Step 4: Run frontend lint, format, tests and build; commit**

---

### Task 2: Shared Formatting, Period Selector, Chart and Typed API Services

**Files:**
- Modify: `web/package.json`, `web/package-lock.json` (add `chart.js`)
- Create: `web/src/app/core/api/api.models.ts`
- Create: `web/src/app/core/api/{summary-api.service,reports-api.service,settings-api.service}.ts`
- Create: `web/src/app/shared/format/{money.pipe,percent.pipe,msk-date.pipe,period.ts}`
- Create: `web/src/app/shared/period-selector/period-selector.{ts,html,scss}`
- Create: `web/src/app/shared/chart/{chart-factory.ts,line-chart.ts,line-chart.html,line-chart.scss}`
- Create tests: `web/src/app/core/api/*.spec.ts`,
  `web/src/app/shared/format/*.spec.ts`,
  `web/src/app/shared/period-selector/period-selector.spec.ts`,
  `web/src/app/shared/chart/{chart-factory,line-chart}.spec.ts`

**Interfaces:**
- `api.models.ts`: типы ответов API (camelCase): `UserResponse`,
  `AuthTokenResponse`, `PnlMetrics`, `MarketplaceMetrics`, `DailyMetrics`,
  `SkuMetrics`, `CategoryMetrics`, `UnavailableMetric`, `SummaryResponse`,
  `ReportJobResponse`, `CreateReportRequest`, `WbTokenStatus`,
  `OzonCredentialsStatus`, `SyncRun`, `SyncAccount`, `SyncFreshness`,
  `SyncStatusResponse`, `SyncStartResponse`, `ProblemDetails`.
- `SummaryApi.getSummary(query: { from: string; to: string; marketplace?: 'wb' | 'ozon' })`
  → `GET /api/v1/dashboard/summary` с query-параметрами (пустой marketplace не
  отправляется).
- `ReportsApi`: `list()` → `GET /api/v1/reports`, `get(id)` →
  `GET /api/v1/reports/{id}`, `create(request: CreateReportRequest)` →
  `POST /api/v1/reports`.
- `SettingsApi`: `getWbTokenStatus()`, `saveWbToken(token)`,
  `deleteWbToken()`, `getOzonStatus()`, `saveOzonCredentials(credentials)`,
  `deleteOzonCredentials()`, `getSyncStatus(marketplace)`,
  `startSync(type: 'full' | 'orders_stocks', marketplace: 'wb' | 'ozon')`.
- `period.ts`: `PeriodPreset = 7 | 30 | 90`;
  `PeriodRange { from: string; to: string; preset: PeriodPreset | null }`;
  `moscowToday(now?: Date): string` (UTC+3, `yyyy-MM-dd`);
  `periodForPreset(preset, today?): PeriodRange` (включительно, `from = today − (days − 1)`);
  `isPeriodRangeValid(range): boolean` (`from <= to`, обе даты ISO).
- Пайпы (pure): `appMoney` (`1 234 567,50 ₽`, `null/undefined` → `—`),
  `appPercent` (`60,00%`, `null` → `—`), `appMskDate` (`yyyy-MM-dd` → `dd.MM.yyyy`),
  `appMskDateTime` (ISO UTC → `dd.MM.yyyy HH:mm` МСК; `null` → `—`).
- `PeriodSelector` (`app-period-selector`): `period = model.required<PeriodRange>()`;
  кнопки пресетов 7/30/90 дней, два `<input type="date">` с labels, подсказка
  при невалидном диапазоне (`from > to`); выбор пресета пересчитывает даты от
  сегодня МСК, ручное изменение дат сбрасывает `preset` в `null`.
- `ChartFactory` (`@Injectable({ providedIn: 'root' })`): `create(canvas:
  HTMLCanvasElement, config): ChartLike` (`ChartLike { destroy(): void; update(): void }`),
  внутри регистрирует tree-shakeable компоненты Chart.js
  (`Chart`, `LineController`, `LineElement`, `PointElement`, `LinearScale`,
  `CategoryScale`, `Tooltip`, `Legend`, `Filler`) и создаёт `new Chart(...)`;
  в spec-файлах подменяется фейком.
- `LineChart` (`app-line-chart`): inputs `labels: string[]`, `datasets:
  { label: string; data: number[]; color: string }[]`, опционально `height`;
  создаёт график через `ChartFactory` после `afterNextRender`/`effect`,
  обновляет данные при изменении inputs, уничтожает график в
  `DestroyRef.onDestroy`; пустые данные — заглушка «Нет данных за период».

**Тесты:**
- `period.ts`: `moscowToday` на границе суток UTC (22:30Z → следующий день
  МСК), пресеты 7/30/90 (включительно), валидация диапазона.
- Пайпы: положительные/отрицательные/нулевые суммы, `null`, проценты и даты
  МСК (включая переход через полночь UTC).
- API-сервисы: корректные URL/методы/тела/query через `HttpTestingController`.
- `PeriodSelector`: выбор пресета обновляет model, ручной ввод дат сбрасывает
  preset, невалидный диапазон показывает сообщение.
- `LineChart`: создаёт график с переданными данными через фейковый
  `ChartFactory`, обновляет при смене inputs, уничтожает при destroy;
  пустые данные показывают заглушку.

- [x] **Step 1: Install chart.js; write failing tests for period utils, pipes, API services, period selector and chart**
- [x] **Step 2: Implement models, API services, formatting pipes and period utils; green**
- [x] **Step 3: Implement PeriodSelector, ChartFactory and LineChart; green**
- [x] **Step 4: Run frontend lint, format, tests and build; commit**

---

### Task 3: Summary Page

**Files:**
- Rewrite: `web/src/app/features/summary/summary-page.{ts,html,scss,spec.ts}`

**Interfaces:**
- Состояние (signals): `period = signal(periodForPreset(30))`,
  `marketplace = signal<'' | 'wb' | 'ozon'>('')`,
  `summary = signal<SummaryResponse | null>(null)`, `loading`, `error`,
  `exporting`, `exportError`. Загрузка через `toObservable(computed(...))` +
  `filter(valid)` + `switchMap(SummaryApi.getSummary)` + `catchError` +
  `takeUntilDestroyed` (устаревшие ответы отменяются).
- Шаблон:
  - Заголовок «Сводка», `app-period-selector` и переключатель маркетплейса
    «Все / WB / Ozon» (Material button-toggle или кнопки).
  - Состояния: загрузка (spinner), ошибка (`error` + кнопка «Повторить»),
    данные.
  - KPI-карточки: GMV заказанный, GMV выкупленный (+ изменение % к прошлому
    периоду), Валовая прибыль (+ маржа), Заказы (выкупы/отмены/возвраты),
    Средний чек, COGS, Единиц без себестоимости; предупреждение
    «COGS неполная — N ед. без себестоимости» при `unitsWithoutCost > 0`.
  - График `app-line-chart` по `series`: линии «GMV заказанный», «GMV
    выкупленный», «Валовая прибыль»; подписи дней `dd.MM`.
  - Блок «По маркетплейсам» (строки WB/Ozon: GMV, выручка, прибыль, маржа).
  - Блок «Топ SKU» (до 20 строк: маркетплейс, SKU, название, заказано,
    выкуплено, COGS, валовая прибыль, маржа) и «По категориям».
  - Примечание по `notAvailable`: список названий недоступных метрик и текст
    «Финансы и реклама маркетплейсов не синхронизированы — нет данных».
  - Кнопка «Скачать XLSX»: `ReportsApi.create({ type: 'summary', marketplace:
    marketplace() || null, dateFrom: period().from, dateTo: period().to })` →
    `router.navigate(['/reports'])`; ошибка показывается в `exportError`.
- Форматирование: суммы — `appMoney`, проценты — `appPercent`, даты — пайпы
  МСК; изменение % считается только как отображение `(current − previous) /
  previous × 100` (`null` при `previous <= 0`) — бизнес-метрики не
  пересчитываются.

**Тесты:**
- При инициализации запрашивает `/api/v1/dashboard/summary` за последние 30
  дней без `marketplace`; отображает KPI, предупреждение о COGS, недоступные
  метрики, таблицы и график (проверяется передача series в `LineChart`).
- Смена пресета на 7 дней и маркетплейса на `wb` отправляет новые query-
  параметры; ручной выбор дат с пресетом `null` работает; невалидный диапазон
  не вызывает HTTP и показывает подсказку.
- Ошибка загрузки показывает `title` из ProblemDetails и кнопка «Повторить»
  повторяет запрос.
- Кнопка «Скачать XLSX» отправляет POST `/api/v1/reports` с текущими
  фильтрами и переходит на `/reports`; ошибка экспорта отображается.
- Нулевая сводка (все нули, `series` пустая) рендерится без ошибок.

- [x] **Step 1: Write failing tests for SummaryPage (load, filters, errors, export)**
- [x] **Step 2: Implement SummaryPage template, styles and logic; green**
- [x] **Step 3: Run frontend lint, format, tests and build; commit**

---

### Task 4: Reports Page

**Files:**
- Create: `web/src/app/features/reports/reports-page.{ts,html,scss,spec.ts}`

**Interfaces:**
- Состояние: `reports = signal<ReportJobResponse[]>([])`, `loading`, `error`,
  `creating`, `formError`, `period = signal(periodForPreset(30))`,
  `marketplace = signal<'' | 'wb' | 'ozon'>('')`.
- `load()` — `ReportsApi.list()`; при ошибке — `problemTitle`; после ответа:
  если есть `queued`/`running`, планирует `setTimeout(load, 1500)` (один
  таймер, очищается в `DestroyRef.onDestroy` и когда активных нет).
- Форма «Новый отчёт»: `app-period-selector`, выбор маркетплейса
  Все/WB/Ozon, кнопка «Сформировать отчёт» (disabled при `creating` или
  невалидном периоде): `ReportsApi.create({ type: 'summary', marketplace:
  marketplace() || null, dateFrom: period().from, dateTo: period().to })`,
  затем `load()`; ошибка `ProblemDetails` показывается в `formError`.
- История: карточки/строки со статусом (цвет/подпись на русском: «В очереди»,
  «Формируется», «Готов», «Ошибка», «Истёк»), периодом, маркетплейсом,
  именем файла, размером (КБ/МБ), датами `appMskDateTime`, текстом ошибки,
  отметкой «Доставлен в чат» при `deliveredAt`; ссылка «Скачать» на
  `downloadUrl` (`target="_blank" rel="noopener"`) только при наличии URL;
  пустое состояние «Отчётов пока нет».
- Доступность: кнопки/ссылки с понятными подписями, поля с `<label>`.

**Тесты:**
- При инициализации загружает список и отображает статусы/файлы/ссылку
  скачивания только при `downloadUrl`.
- Создание отчёта отправляет корректный POST и перезагружает список; ошибка
  создания показывается.
- Невалидный период блокирует/отклоняет создание без HTTP.
- Polling: при `queued`/`running` через 1.5 с идёт повторный GET; когда все
  отчёты завершены — таймер больше не планируется; при destroy таймер
  очищается.
- Ошибка загрузки списка и повтор.

- [x] **Step 1: Write failing tests for ReportsPage (list, create, polling, errors)**
- [x] **Step 2: Implement ReportsPage template, styles and logic; green**
- [x] **Step 3: Run frontend lint, format, tests and build; commit**

---

### Task 5: Settings Page

**Files:**
- Create: `web/src/app/features/settings/settings-page.{ts,html,scss,spec.ts}`

**Interfaces:**
- Загрузка при инициализации: `SettingsApi.getWbTokenStatus()`,
  `getOzonStatus()`, `getSyncStatus('wb')`, `getSyncStatus('ozon')` (ошибки по
  секциям независимы; общий/секционные `error`).
- WB-токен: статус (`configured`, `isActive`, `updatedAt`), поле
  `input type="password"` с label «Токен Wildberries», кнопка «Сохранить»
  (`saveWbToken`, при пустом поле — локальная ошибка, без HTTP), inline-
  сообщение успеха, очистка поля, обновление статуса; ошибка — `problemTitle`;
  удаление: кнопка «Удалить токен» → inline «Подтвердить удаление» / «Отмена»
  → `deleteWbToken()`, статус сбрасывается/перезагружается.
- Ozon-креды: статус (`configured`, `isActive`, `hasPerformanceKey`,
  `updatedAt`), поля `Client-Id`, `Api-Key`, `PerformanceApiKey`
  (опционально), кнопка «Сохранить» (пустые `clientId`/`apiKey` — локальная
  ошибка), `saveOzonCredentials({ clientId, apiKey, performanceApiKey:
  value.trim() || null })`, очистка полей и обновление статуса; удаление с
  inline-подтверждением.
- Синхронизация: две секции (WB и Ozon) — аккаунт (`isActive`,
  `hasCredentials`), последний запуск (`status`, `type`, `trigger`,
  `startedAt`/`finishedAt`/`durationMs`, `error`, счётчики `products/prices/
  stocks/orders/sales`), свежесть (`freshness`), кнопки «Полная синхронизация»
  (`full`) и «Заказы и остатки» (`orders_stocks`) → `SettingsApi.startSync`,
  ошибка `ProblemDetails` рядом с кнопками, после успеха — `loadSync()`;
  polling статуса каждые 1.5 с, пока `activeRun != null` (очистка таймера).
- Показывать `username` из `AuthService`/`TokenStore` и информацию о том, что
  настройки allowlist/расписания/порогов появятся позже (без фиктивных
  контролов).

**Тесты:**
- При инициализации загружает 4 ресурса и отображает статусы WB/Ozon и
  синхронизации.
- Сохранение WB-токена отправляет PUT `{ token }`, обновляет статус и очищает
  поле; ошибка 400/502 показывает `title`; удаление требует подтверждения и
  шлёт DELETE.
- Сохранение кредов Ozon отправляет корректный payload (пустой
  `performanceApiKey` → `null`), ошибка пустых полей не шлёт HTTP; удаление с
  подтверждением.
- Ручной запуск `full`/`orders_stocks` для WB/Ozon шлёт корректный POST, ошибка
  `409` («Синхронизация уже выполняется» / «Ozon не настроен») отображается;
  при `activeRun` включается polling и останавливается при его завершении.

- [x] **Step 1: Write failing tests for SettingsPage (statuses, token forms, sync actions, polling)**
- [x] **Step 2: Implement SettingsPage template, styles and logic; green**
- [x] **Step 3: Run frontend lint, format, tests and build; commit**

---

### Task 6: Documentation, Verification and Demo

**Files:**
- Create: `docs/adr/0007-mini-app-v1.md`
- Modify: `docs/adr/README.md`, `README.md`, `CHANGELOG.md`,
  `docs/tasks/sprint-4.md`
- Create (optional dev helper): `scripts/mini-app-dev-initdata.py` — генерация
  валидного Telegram `initData` для dev-бота (`Telegram:BotToken` из
  Development) и username `dev` для локальной демонстрации Mini App в браузере
- Create (optional dev helper): `scripts/mini-app-dev-harness.js` — имитация
  `window.Telegram.WebApp` в браузере для локальной демонстрации
- Modify: `.github/workflows/ci.yml` (только если нужно — frontend job уже
  запускает lint/format/test/build)

- [x] **Step 1: Write ADR 0007 (auth-поток JWT в памяти + single-flight re-auth, Telegram theme/BackButton/safe area/start_param, shell и lazy-роутинг, экраны Сводка/Отчёты/Настройки, Chart.js за фабрикой, форматирование ru-RU/МСК, ограничения)**
- [x] **Step 2: Update README (Mini App v1, локальная демонстрация с dev initData/Telegram WebApp, ограничения спринта 4), CHANGELOG, ADR index**
- [x] **Step 3: Run full verification**
  - backend: `dotnet restore`, `dotnet build -c Release`, `dotnet test -c Release --no-build`, `dotnet format --verify-no-changes`, `dotnet ef migrations has-pending-model-changes ...`, `docker compose config --quiet`
  - frontend: `npm ci`, `npm run lint`, `npm run format:check`, `npm test -- --watch=false`, `npm run build`
- [x] **Step 4: Demonstrate in browser: dev-up + API + `ng serve`; открыть Mini App с валидным dev `initData` и имитацией Telegram WebApp; проверить заглушку вне Telegram, тёмную/светлую тему, навигацию и BackButton, «Сводку» с mock-данными (фильтры, график, таблицы, экспорт XLSX), «Отчёты» (создание, polling, скачивание), «Настройки» (токены, статус и ручной запуск синхронизации); убедиться, что `initData`/JWT не попадают в localStorage и логи; остановить серверы/контейнеры**
- [x] **Step 5: Update checkboxes and commit**

---

## Out of Scope for Sprint 4

- Остальные дашборды (воронка, ассортимент/ABC/XYZ, стоки/OOS, реклама,
  отзывы, поиск, финансы, поставки, цены) — спринты 5 и 7.
- AI-чат и кнопка «Спросить ИИ» — спринт 6.
- UI allowlist, расписания, порогов алертов, лимитов ИИ и шаблонов (FR-14) —
  после появления соответствующих API (спринты 5–7).
- UI себестоимости (импорт XLSX/1С, ручной ввод) — спринт 7.
- Прод-деплой (Dockerfile, `compose.prod.yaml`, Caddy, раздача статики из
  API), реальный Telegram-туннель и проверка на реальном боте/устройстве,
  Playwright e2e — вне спринта 4.
- Изменения backend API/схемы БД: используются существующие эндпоинты
  спринтов 0–3.
