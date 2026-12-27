# ADR 0007 — Telegram Mini App v1: auth-поток, тема и экраны

- Статус: Принято
- Дата: 2026-12-27
- Опирается на: ADR 0003, ADR 0006

## Контекст

Спринт 4 добавляет Telegram Mini App v1 на Angular 22: автоматический вход по
`initData` с JWT только в памяти и тихой переавторизацией по 401, тему
Telegram, hash-роутинг с lazy-экранами, нижнюю навигацию, `BackButton`, safe
area и deep-link через `start_param`, а также экраны «Сводка», «Отчёты» и
«Настройки». Результат спринта — Mini App открывается в Telegram и работает с
реальным API спринтов 0–3. Новые API и миграции не требуются: используются
существующие `/api/v1/auth/telegram`, `/api/v1/me`,
`/api/v1/dashboard/summary`, `/api/v1/reports`, `/api/v1/settings/wb/token`,
`/api/v1/settings/ozon/credentials`, `/api/v1/sync` и `/api/v1/sync/status`.

`initData` — bearer-credential, а JWT даёт доступ ко всем данным пользователя,
поэтому оба хранятся только в памяти и не попадают в `localStorage`,
`sessionStorage`, URL и логи. Бизнес-метрики не пересчитываются в UI: сводка,
P&L, `cogsComplete`/`unitsWithoutCost` и `notAvailable` приходят с бэкенда,
фронтенд только форматирует и отображает их. Реальный Telegram-клиент и
публичный HTTPS-адрес на старте спринта недоступны — UI проверялся в браузере
с имитацией `Telegram.WebApp` и unit-тестами.

## Решение

### Auth-поток: JWT только в памяти

- `TokenStore` (`providedIn: 'root'`) хранит signals `token`, `expiresAt`,
  `user`, производный `isAuthenticated` и `hasValidSession(now)` с запасом
  30 секунд до истечения. Персистентности нет: перезагрузка страницы теряет
  сессию и повторно авторизует пользователя по `initData`.
- `AuthService`:
  - `ensureAuthenticated()` возвращает `of(true)` при валидной сессии,
    `of(false)` вне Mini App (без HTTP) и `signIn().pipe(map(() => true),
    catchError(() => of(false)))` иначе;
  - `signIn()` отправляет `POST /api/v1/auth/telegram` с `{ initData }`,
    сохраняет ответ в `TokenStore`; параллельные вызовы получают один
    разделяемый Observable (`shareReplay({ bufferSize: 1, refCount: false })`),
    `pending` сбрасывается в `finalize`, ошибка очищает сессию;
  - `reauthenticate()` очищает `TokenStore` и возвращает `accessToken` нового
    входа (single-flight через `signIn()`);
  - `signOut()` очищает сессию.
- `authInterceptor` (`HttpInterceptorFn`): пропускает `/api/v1/auth/*`,
  прикрепляет `Authorization: Bearer <token>` к остальным запросам. На 401
  (не-auth запрос) лениво получает `AuthService` и `Router` через `Injector`
  (без циклической зависимости с `HttpClient`), вызывает `reauthenticate()`:
  при успехе повторяет исходный запрос один раз с новым токеном через
  `next(...)`, при ошибке очищает сессию, переходит на `/error` и
  пробрасывает исходную 401. Повтор выполняется через `next(...)` и не
  проходит текущий интерцептор заново, поэтому зацикливания нет; отдельный
  `HttpContextToken` `SKIP_REAUTH` из плана не понадобился. Ошибка retry
  уходит в компонент, не запуская повторную переавторизацию.
- `authGuard`: вне Mini App возвращает `false`, чтобы шаблон вне Telegram
  оставался заглушкой без перехода на `/error`; внутри Mini App вызывает
  `ensureAuthenticated()` и пускает к shell только после успешного входа,
  иначе возвращает `UrlTree('/error')`. `AccessDeniedPage` показывает
  объяснение про allowlist и кнопку «Повторить» (повторный
  `ensureAuthenticated()`; при успехе — переход на `/summary`). `/api/v1/auth/dev`
  фронтендом не используется.
- `initData` читается из `TelegramService.initData` непосредственно в момент
  запроса, не логируется и не сериализуется в URL/хранилища.

### Тема Telegram, BackButton, safe area и deep-link

- `TelegramWebApp` расширен опциональными полями `colorScheme`, `themeParams`,
  `initDataUnsafe.start_param`, `BackButton` (`show`/`hide`/`onClick`/
  `offClick`), `setHeaderColor`, `setBackgroundColor`,
  `disableVerticalSwipes`, `onEvent`/`offEvent`; вне Telegram сервис работает
  с заглушкой `isMiniApp = false`.
- `TelegramService` определяет Mini App по непустому `initData`. Внутри Mini
  App конструктор вызывает `ready()`, `expand()`,
  `disableVerticalSwipes()`, применяет тему, подписывается на `themeChanged` и
  один раз регистрирует `BackButton.onClick`, делегирующий текущему
  обработчику.
- `applyTheme()` маппит ключи `themeParams` (`bg_color`, `text_color`,
  `hint_color`, `link_color`, `button_color`, `button_text_color`,
  `secondary_bg_color`, `header_bg_color`, `accent_text_color`,
  `section_bg_color`, `section_header_text_color`, `subtitle_text_color`,
  `destructive_text_color`, `bottom_bar_bg_color`) в CSS-переменные
  `--tg-theme-*` на `document.documentElement` (отсутствующие удаляются),
  выставляет `data-theme` и `style.colorScheme`, а также
  `setHeaderColor`/`setBackgroundColor` по `bg_color`. Сигнал `colorScheme`
  обновляется при `themeChanged`; `showBackButton(handler)` сохраняет
  обработчик и вызывает `show()`, `hideBackButton()` очищает его и вызывает
  `hide()`.
- Material 3-тема в `web/src/styles.scss` задана через `mat.theme` (палитры
  azure/blue, density 0, Roboto с системным fallback-стеком); `color-scheme`
  переключается по `html[data-theme]`, прикладные CSS-переменные имеют
  тёмные переопределения. Angular Material 22 используется без
  `@angular/animations` и `provideAnimationsAsync()` — анимации не требуются.
- `Shell` (lazy): шапка «MP Analytics» + `username` из `TokenStore`, контент
  `<router-outlet />`, нижняя навигация «Сводка / Отчёты / Настройки» с
  `routerLinkActive` и `ariaCurrentWhenActive="page"`, отступы safe area
  (`env(safe-area-inset-*)`). На `NavigationEnd` `BackButton` скрывается на
  `/summary` (и `/`), на остальных маршрутах показывается с обработчиком
  перехода на `/summary`; при destroy shell кнопка скрывается. `start_param`
  (`summary`, `reports`, `settings`) применяется один раз после входа, если
  начальный URL — `/summary`; неизвестные значения игнорируются.
- Роутинг — hash (`withHashLocation()`), lazy `loadComponent`, заголовки
  «… — MP Analytics», `/error` вне shell, `**` → `/summary`. Hash-роутинг
  выбран, чтобы Mini App работал при раздаче статики без SPA-fallback.

### Общие сервисы и форматирование

- Типизированные API-сервисы (`SummaryApi`, `ReportsApi`, `SettingsApi`) с
  относительными путями `/api/v1/...` и моделями в camelCase; ошибки
  показываются через `problemTitle(error)` — `title` из `ProblemDetails`, иначе
  «Не удалось выполнить запрос. Попробуйте ещё раз.».
- Периоды — включительные даты `yyyy-MM-dd` в МСК (фиксированный UTC+3):
  `moscowToday()`, `periodForPreset(7|30|90)` (`from = today − (days − 1)`),
  `isPeriodRangeValid()` (`from <= to`). `PeriodSelector` — кнопки 7/30/90
  дней и два `<input type="date">`; ручной ввод сбрасывает `preset` в `null`,
  невалидный диапазон показывает подсказку и не вызывает HTTP.
- Чистые пайпы: `appMoney` (`1 234 567,50 ₽`, `null` → `—`), `appPercent`
  (`60,00%`), `appSignedPercent` (`+25,0%` / `−…`), `appMskDate`
  (`dd.MM.yyyy`), `appMskDateTime` (`dd.MM.yyyy HH:mm` МСК). Изменение к
  прошлому периоду — только отображение `(current − previous) / previous`
  (`percentChange()`, `null` при `previous <= 0`), бизнес-метрики не
  пересчитываются.
- График: `ChartFactory` регистрирует tree-shakeable компоненты Chart.js
  (`LineController`, `LineElement`, `PointElement`, `LinearScale`,
  `CategoryScale`, `Tooltip`, `Legend`, `Filler`) и создаёт линейный график
  через `CHART_CONSTRUCTOR` (InjectionToken с реальным `Chart` по умолчанию —
  в тестах подменяется фейком). `LineChart` создаёт график после появления
  canvas, обновляет данные через `setData`, уничтожает в
  `DestroyRef.onDestroy`; пустые данные показывают «Нет данных за период».
  `chart.js` — единственная новая npm-зависимость (4.6.4) и попадает только в
  lazy-чанк «Сводки».

### Экраны

- **Сводка** (`features/summary`): период по умолчанию — 30 дней МСК,
  переключатель маркетплейса «Все / WB / Ozon». Поток запросов
  `toObservable(computed(...))` → `filter(valid)` → `switchMap(SummaryApi.getSummary)`
  отменяет устаревшие ответы; ошибка с кнопкой «Повторить». Показываются
  KPI-карточки (GMV заказанный и выкупленный с изменением, валовая прибыль с
  маржой и изменением, заказы с выкупами/отменами/возвратами, средний чек,
  COGS и единицы без себестоимости), предупреждение «COGS неполная — N ед. без
  себестоимости» при `unitsWithoutCost > 0`, график по дням (GMV заказанный,
  GMV выкупленный, валовая прибыль; подписи `dd.MM`), таблицы «По
  маркетплейсам», «Топ SKU» (до 20 строк в порядке бэкенда) и «По
  категориям», блок `notAvailable` с текстом «Финансы и реклама маркетплейсов
  не синхронизированы — нет данных». Кнопка «Скачать XLSX» создаёт отчёт
  `{ type: 'summary', marketplace, dateFrom, dateTo }` с текущими фильтрами и
  переходит на `/reports`; ошибка показывается рядом с кнопкой.
- **Отчёты** (`features/reports`): форма создания summary-отчёта (период по
  умолчанию 30 дней, маркетплейс «Все / WB / Ozon»), список `GET /api/v1/reports`
  с русскими статусами («В очереди», «Формируется», «Готов», «Ошибка»,
  «Истёк»), периодом, маркетплейсом, именем файла, размером, датами МСК,
  ошибкой и отметкой «Доставлен в чат». Ссылка «Скачать» (`target="_blank"`,
  `rel="noopener"`) выводится только при наличии `downloadUrl`. Пока в списке
  есть `queued`/`running`, список опрашивается каждые 1.5 с; таймер
  очищается при destroy и не планируется, когда активных job'ов не осталось.
- **Настройки** (`features/settings`): статус WB-токена и Ozon-кредов
  (`configured`, `isActive`, `hasPerformanceKey`, `updatedAt`), формы
  сохранения с очисткой полей после успеха (пустой `PerformanceApiKey`
  отправляется как `null`), локальная валидация пустых полей без HTTP,
  удаление с inline-подтверждением («Подтвердить удаление» / «Отмена»).
  Секция синхронизации для WB и Ozon: аккаунт, активный/последний запуск,
  счётчики, свежесть данных, кнопки «Полная синхронизация» (`full`) и
  «Заказы и остатки» (`orders_stocks`) → `POST /api/v1/sync`; статус
  обновляется после запуска и опрашивается каждые 1.5 с, пока есть
  `activeRun`. Ошибки `ProblemDetails` показываются рядом с соответствующей
  формой/секцией. Внизу — пояснение, что управление allowlist, расписанием и
  порогами алертов появится после добавления соответствующих API.

### Dev-помощники и проверка

- `scripts/mini-app-dev-initdata.py` генерирует валидный Telegram `initData`
  для Development-бота (placeholder-токен, пользователь `dev`, опциональный
  `--start-param`) — только для локальной демонстрации.
- `scripts/mini-app-dev-harness.js` имитирует `window.Telegram.WebApp` в
  обычном браузере (`tgInitData`, `tgTheme`, `tgStartParam` в query-параметрах)
  и не входит в production-сборку: для демо файл временно копируется в
  `web/public/`, а `web/src/index.html` временно подключает его вместо
  скрипта Telegram (инструкция — в README).
- Тесты — Vitest + Angular TestBed + `HttpTestingController`; polling
  проверяется `vi.useFakeTimers()`, Chart.js — через подмену
  `CHART_CONSTRUCTOR`. Сборка, линтеры, форматирование и тесты frontend уже
  входят в CI; новых backend-пакетов и миграций нет.

## Последствия

- Сессия живёт только до перезагрузки страницы; повторный вход происходит
  автоматически по `initData`, пока он валиден (24 часа). Это осознанный
  компромисс ради безопасности: JWT и `initData` не сохраняются на диске.
- Mini App v1 содержит только «Сводку», «Отчёты» и «Настройки». Остальные
  дашборды, AI-чат и кнопка «Спросить ИИ», UI себестоимости, allowlist,
  расписаний и порогов алертов — в следующих спринтах; настройки показывают
  это явно, без фиктивных контролов.
- Реальный Telegram-клиент и устройство не проверялись: контракт
  `window.Telegram.WebApp` покрыт unit-тестами и локальной имитацией в
  браузере. Прод-развёртывание (Dockerfile, `compose.prod.yaml`, Caddy,
  CSP/iframe `web.telegram.org`, HTTPS-адрес для BotFather) остаётся вне
  спринта 4; вне Telegram приложение по-прежнему показывает заглушку.
- `chart.js` увеличивает lazy-чанк «Сводки» (основной бандл не растёт);
  график уничтожается при destroy. `@angular/animations` не добавлялся —
  Material 22 работает без него.
- Генерация dev `initData` и harness-скрипт не должны использоваться в
  production; `tgInitData` в URL допустим только для локального стенда.
