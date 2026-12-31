# Changelog

Все значимые изменения проекта. Формат — [Keep a Changelog](https://keepachangelog.com/ru/1.1.0/).

## [Unreleased]

### Added

- Выборочная синхронизация блоков WB и Ozon (ADR 0022): `POST /api/v1/sync`
  принимает `blocks`, запуск `selected` сохраняет `blocks` и предупреждения
  в `sync_runs` (миграция `AddSelectiveSync`), каждый блок можно обновить
  отдельно, не сдвигая окно заказов/продаж; Ozon ads недоступен без
  Performance API-ключа.
- Каталог блоков и ограничений API для WB/Ozon в `SyncBlockCatalog` и
  документ [docs/marketplace-api.md](docs/marketplace-api.md) с полным
  индексом методов Ozon Seller API, Ozon Performance API и Wildberries API,
  моделями доступа и ограничениями используемых блоков.
- В настройках синхронизации — выбор блоков, отображение требований,
  лимитов, периода, свежести, недоступности и предупреждений запуска;
  Telegram-статус показывает выбранные блоки и предупреждения.

### Changed

- Учёт ограничений методов в live-клиентах: WB заказы/продажи продолжают
  выгрузку по `lastChangeDate` после 80 000 строк, отзывы пагинируются,
  вопросы и Ozon-аналитика/поиск предупреждают о достижении лимитов;
  размеры страниц и батчей ограничиваются документированными максимумами.
  `PerformanceBaseUrl` Ozon по умолчанию исправлен на
  `https://api-performance.ozon.ru`.

- Live-интеграции WB и Ozon приведены к актуальным API и лимитам (ADR 0021):
  WB переведён на stocks-report, feedbacks/questions, sales-funnel
  products/history (история за последние 7 дней), search-texts, detailed
  sales reports с `limit=100000`, supplies list/details и fullstats с
  фильтрацией статусов кампаний; Ozon — на cursor-пагинацию отправлений,
  `/v2/review/list`, `/v1/question/list`, `/v1/search-queries/top`,
  `/v1/analytics/data`, accrual-финансы, supply-order list/get и индексы
  цен конкурентов. Лимиты методов приведены к документации провайдеров с
  5% запасом (WB funnel/search 3/мин, finance 1/мин, supplies 30/мин;
  Ozon funnel 1/мин, supplies 30/мин); ошибки API содержат путь и
  санитизированную сводку ответа, учитывается `X-Ratelimit-Retry`.
- Multi-user workspaces (ADR 0020): доменные эндпоинты `/api/v1/*` требуют
  заголовок `X-Workspace-Id` (управляющие маршруты `/api/v1/workspaces/{id}`
  авторизуются по id в пути); данные, фоновые задачи, бот, ИИ-кэш, алерты,
  отчёты и S3-префиксы `workspaces/{workspaceId}/reports/` изолированы по
  рабочему пространству; глобальные события `auth.*`/`admin.*` не попадают в
  аудит пространства. Старые клиенты без заголовка получают
  `400 workspace_required`.
- JWT: срок жизни сокращён до 15 минут (диапазон 5–30 минут), добавлены
  `token_version` и `POST /api/v1/auth/logout-all`, кольцо ключей подписи с
  `kid` (`Jwt:SigningKeys:<keyId>` и `Jwt:ActiveKeyId`) при сохранении
  совместимости с одиночным `Jwt:SigningKey`.
- Отчёты: пресигн-ссылки живут 1–5 минут (`Reports:DownloadUrlTtlMinutes`,
  по умолчанию 5, вместо `DownloadUrlTtlHours`), лимит документа Telegram —
  50 МБ (`Reports:BotMaxFileBytes`), большие файлы доставляются короткой
  ссылкой с перевыпуском командой `/report <id>`.
- Ревью русскоязычных текстов Mini App: раздел «Проводник данных»
  переименован в «Таблицы данных» (мобильная навигация — «Таблицы»);
  унифицированы названия разделов и метрик (Обзор, «Себестоимость»,
  «Упущенные продажи», «Стандартная» плотность), уточнены пустые
  состояния, подсказки, подписи таблиц и параметров сохранённых
  представлений; убраны жаргонные сокращения и кальки.

### Added

- Рабочие пространства и роли Owner/Admin/Editor/Viewer: личное пространство
  при первом входе, создание/переименование/переключение, управление
  участниками, передача владения, защита последнего Owner, выход и удаление
  пространства Owner-ом с подтверждением названия (немедленный отзыв доступа,
  фоновая очистка S3 и каскадное удаление данных с сохранением аудита).
- Конвертное шифрование ключей WB/Ozon (ADR 0020): отдельный DEK на кабинет,
  KEK с `key_id`, AAD по пространству/кабинету/маркетплейсу, таблица
  `account_credentials`; CLI `--secrets-status`, `--secrets-migrate`,
  `--secrets-rewrap`; управление подключениями только Owner/Admin.
- Идемпотентная миграция существующих данных `--migrate-legacy-workspace` в
  пространство «Основное» с явным Owner/участниками, fail-closed проверкой
  `alert_rules.chat_id`, переносом S3-отчётов под workspace-префикс и
  аудитом; конфигурация `Workspaces:LegacyMigration`.
- Mini App: переключатель и создание рабочих пространств в оболочке,
  управление участниками/ролями и удалением в настройках, ролевые ограничения
  подключений, синхронизации и алертов, workspace-scoped предпочтения и
  сохранённые представления, заголовок `X-Workspace-Id` в interceptor.
- Telegram-бот: выбор пространства командой `/workspace`, проверка членства
  получателей алертов и дайджестов, ссылки на большие отчёты с командой
  `/report <id>`.

- Analytics Workspace v2 (ADR 0019): сворачиваемая оболочка с боковой
  навигацией, верхней панелью, хлебными крошками, палитрой команд
  (`Ctrl/⌘K`), уведомлениями и мобильной нижней навигацией; канонические
  маршруты `/overview`, `/analytics`, `/analytics/{шаблоны}`, `/explorer`,
  `/reports`, `/views`, `/costs`, `/ai`, `/settings` с редиректами старых
  ссылок.
- Страницы рабочего пространства: Обзор с KPI-спарклайнами и «Важными
  изменениями»; Аналитика с конфигуратором метрик, сравнением периодов,
  графиками и таблицей разбивки; Таблицы данных с 5 наборами, поиском,
  фильтрами, группировкой, виртуальным окном, настройкой колонок и CSV;
  Отчёты с поиском/фильтрами истории, дублированием и drawer деталей;
  Сохранённые представления с поиском, фильтрами, переименованием,
  дублированием и удалением; Настройки с секциями внешнего вида, форматов,
  рабочего пространства, подключений, синхронизации и алертов.
- Пользовательские предпочтения (тема, плотность, боковая панель, форматы
  чисел и дат) с сохранением в браузере и реактивными форматтерами;
  сохранённые представления v1 в `localStorage` с привязкой к владельцу.
- Дизайн-система расширена токенами shell, data grid, tabs, drawer, dialog,
  popover, tooltip, toast, skeleton, empty, saved view, command palette и
  компонентами `Sparkline`, `BarChart`, `DetailDrawer`,
  `SavedViewDialog`, `SaveViewButton`, `CommandPalette`,
  `NotificationsPanel`.
- По итогам устранения Medium/Low-ревью (ADR 0015): CLI
  `--bind-user <username> <telegram_id>` для строгой привязки Telegram ID
  (идемпотентно, с отказом при другом ID и аудитом
  `admin.allowlist_user.bound`); миграция `AddSyncFreshnessAndCleanupIndexes`
  с индексами свежести по `(account_id, updated_at)` и очистки снимков по
  `captured_at`; кэш `/health` на 5 секунд; дедупликация вебхука Telegram по
  `update_id`; `RecordingTimeProvider` и FIFO sentinel-тесты для
  детерминированных проверок задержек и вебхука.
- Bootstrap монорепозитория: `.gitignore`, `.editorconfig`, `global.json`,
  локальный `dotnet-ef`, README, AGENTS.md, CHANGELOG и ADR.
- Локальная инфраструктура: PostgreSQL 17 и S3-совместимое хранилище Silo в
  `compose.yaml`, скрипты `scripts/dev-up.sh` и `scripts/dev-down.sh`.
- План спринта 0 — `docs/tasks/sprint-0.md`.
- Backend: solution из проектов `Api`, `Core`, `Infrastructure`, `Ai`, `Jobs`,
  `Contracts` и тестовых проектов; health-check `/health` и OpenAPI
  `/openapi/v1.json`; структурированные JSON-логи консоли.
- PostgreSQL/EF Core: контекст данных и миграция `InitialCreate` с таблицей
  `allowed_users`, уникальными индексами и concurrency token для
  `telegram_user_id`.
- Авторизация Mini App: валидация Telegram `initData` (включая `signature`),
  привязка allowlist по `username`/`telegram_user_id`, JWT на 1 час,
  эндпоинты `/api/v1/auth/telegram`, `/api/v1/auth/dev` (только Development)
  и `/api/v1/me`; dev-seed пользователя в Development.
- Angular 22 Mini App: определение Telegram, `ready()`/`expand()`, заглушка
  вне Telegram, маршрут «Сводка», Angular Material, hash-роутинг, прокси
  `/api` и `/health`, unit-тесты на Vitest, ESLint и Prettier.
- CI (`.github/workflows/ci.yml`): backend (build, tests, format), frontend
  (lint, format, tests, build), валидация `compose.yaml`; Dependabot для
  NuGet, npm и GitHub Actions.
- ADR 0001 (стек и структура), ADR 0002 (локальный S3), ADR 0003
  (аутентификация и allowlist).
- Спринт 1 (коннектор Wildberries): план `docs/tasks/sprint-1.md`, ADR 0004.
- Миграция `AddWbIntegration`: таблицы `accounts`, `products`,
  `prices_snapshot`, `stocks_snapshot`, `orders`, `order_items`, `sales`,
  `sync_runs` (частичный уникальный индекс активного запуска на аккаунт),
  `raw_payloads`; `Guid` v7, `numeric(18,2)` для денег, `timestamptz` UTC.
- Шифрованное хранение токена WB (AES-256-GCM, `Security:TokenEncryptionKey`),
  проверка валидности через `/ping`, замена и удаление; API
  `GET/PUT/DELETE /api/v1/settings/wb/token` (Bearer, токен не возвращается).
- WB-коннектор за `IWbClient`: `LiveWbClient` (пагинация карточек и цен,
  rate limiting по методам, retry/backoff с `Retry-After`, WireMock-тесты) и
  детерминированный `MockWbClient` (12 товаров, 3 склада, 30 дней заказов и
  продаж с отменами и возвратами); переключение `Integrations:Wb:Mode`.
- Синхронизация `WbSyncRunner`: типы `full`/`orders_stocks`, первый backfill
  30 дней, инкрементальное окно с перекрытием 10 минут, идемпотентные upsert,
  raw-слой с TTL 90 дней, защита от параллельных запусков (409), восстановление
  зависших `running`-запусков при старте в Development; API `POST /api/v1/sync`
  (202, фоновая очередь) и `GET /api/v1/sync/status` (счётчики, свежесть).
- Quartz-расписание: полная синхронизация ежедневно 03:00 МСК, заказы/остатки
  каждые 30 минут 09:00–21:00 МСК, очистка просроченных `raw_payloads`;
  отключается `Sync:Scheduling:Enabled=false`.
- Development: seed WB-аккаунта с mock-токеном (`Dev:SeedMockWbAccount`) и
  скрипт `scripts/seed-demo.sh` для демонстрации 30-дневной синхронизации.
- Спринт 2 (Ozon, единый каталог WB+Ozon, COGS): план `docs/tasks/sprint-2.md`,
  ADR 0005.
- Шифрованное хранение кредов Ozon (`Client-Id`, `Api-Key`, опциональный
  `PerformanceApiKey`, AES-256-GCM через общий `ISecretProtector`), валидация
  через Seller API, API `GET/PUT/DELETE /api/v1/settings/ozon/credentials`
  (ключи не возвращаются и не логируются); в Development — seed Ozon-аккаунта
  с mock-кредами (`Dev:SeedMockOzonAccount`).
- Ozon-коннектор за `IOzonClient`: `LiveOzonClient` (заголовки `Client-Id`/
  `Api-Key`, методы `/v3/product/list`, `/v3/product/info/list`,
  `/v5/product/info/prices`, `/v4/product/info/stocks`,
  `/v3/posting/fbo/list`, `/v4/posting/fbs/list`, WireMock-тесты) и
  детерминированный `MockOzonClient` (12 товаров, цены, остатки FBO/FBS,
  30 дней отправлений FBO/FBS); общий с WB `ApiRequestExecutor` (retry/backoff,
  `Retry-After`, rate limiting); переключение `Integrations:Ozon:Mode`.
- Обобщённая синхронизация: `ISyncRunner`, `IWbSyncRunner : ISyncRunner`,
  `IOzonSyncRunner`, базовый `MarketplaceSyncRunner` и общий
  `SyncUpsertStore`; `OzonSyncRunner` (каталог, цены, остатки, отправления,
  продажи только по `delivered`, raw-слой `ozon.*` с TTL 90 дней);
  `POST /api/v1/sync` и `GET /api/v1/sync/status` поддерживают `marketplace`
  (`wb` по умолчанию, `ozon`), параллельные запуски независимы по аккаунтам.
- Quartz-задачи Ozon: `ozon-full-sync` (ежедневно 03:00 МСК) и
  `ozon-orders-stocks-sync` (каждые 30 минут 09:00–21:00 МСК); всего 5 job'ов.
- Единый каталог WB+Ozon: миграция `AddCatalogLinks` (`product_links` с
  частичными уникальными индексами активных привязок, `product_link_history`),
  автосопоставление по баркоду (приоритет) и артикулу (trim, регистронезависимо)
  с пропуском неоднозначных товаров и разъединённых пар, ручные операции
  confirm/unlink/manual link, история с автором из JWT, API `/api/v1/catalog`
  (`links`, `links/{id}`, `history`, `confirm`, `auto-match`, `unmatched`);
  автосопоставление запускается после полной синхронизации.
- COGS-модель: миграция `AddCostHistory` (`cost_history`, уникальность
  `(sku, effective_from)`), версии себестоимости с `effective_from`,
  нормализация SKU (trim + upper), валидация сумм (`numeric(18,2)`, не
  отрицательны, ≤ 2 знаков), выбор актуальной версии на дату, API
  `/api/v1/costs` (`PUT /{sku}`, `GET /?effectiveOn=`, `GET /{sku}`).
- `scripts/seed-demo.sh` синхронизирует WB и Ozon (mock) и печатает сводку
  каталога (suggested/confirmed/несопоставленные товары).
- Спринт 3 (метрики, P&L, XLSX-отчёты в S3, Telegram-бот): план
  `docs/tasks/sprint-3.md`, ADR 0006, реестр метрик `docs/metrics.md`.
- Количество единиц в позициях: миграция `AddLineQuantities`
  (`order_items.quantity`, `sales.quantity`; WB — 1 и -1 для сторно, Ozon —
  количество из отправления); GMV, COGS и счётчики единиц считаются по
  количеству, сторно уменьшает нетто.
- Семантический слой метрик и P&L: МСК-периоды (`MoscowTime`, включительные
  даты, по умолчанию 30 дней, максимум 366, предыдущий период той же длины),
  `MetricRegistry` (13 доступных метрик и 9 финансовых/рекламных с
  `available = false`), чистый `SummaryMetricsCalculator`,
  `SummaryMetricsService`, `MetricsRepository` (EF Core, один запрос фактов),
  API `GET /api/v1/dashboard/summary` (периоды, маркетплейсы, дни, SKU,
  категории, `notAvailable`) и `GET /api/v1/metrics`; dev-seed mock-COGS для
  14 SKU (`Dev:SeedMockCosts`).
- S3-хранилище: `IFileStorage` / `S3FileStorage` (AWSSDK.S3, `ForcePathStyle`),
  настройки `Storage:*`, идемпотентное создание бакета, lifecycle-правило
  `reports/` на 30 дней, presigned GET-ссылки, `StorageException` без секретов;
  в Development бакет и правило создаются при старте; интеграционные тесты
  поднимают Silo рядом с PostgreSQL.
- XLSX-отчёты: `ReportDocument`, `IReportExporter`, `XlsxReportExporter`
  (ClosedXML 0.105.1) с листами «Сводка», «По SKU», «По дням», «По
  категориям».
- Асинхронные отчёты: миграция `AddReportJobs` (`report_jobs` со статусами
  `queued`/`running`/`succeeded`/`failed`/`expired`, индексы), `ReportService`,
  `ReportProcessor` (S3-ключ `reports/{yyyy}/{MM}/{id}.xlsx`, имя
  `report-summary-{from}_{to}[-wb|-ozon].xlsx`), `ReportCleanupService`,
  in-memory очередь `ReportJobDispatcher` + `ReportBackgroundWorker`; API
  `/api/v1/reports` (`POST /` 202 + `Location`, `GET /`, `GET /{id}` с
  presigned-ссылкой на 24 часа только для `succeeded` и неистёкших); при
  старте Development зависшие `queued`/`running` помечаются `failed`.
- Telegram-бот: `Telegram:WebhookSecret` (обязателен в Production) и
  `Telegram:ApiBaseUrl` (override Bot API), `POST /telegram/webhook` с
  constant-time проверкой `X-Telegram-Bot-Api-Secret-Token` (SHA-256) и
  `ProblemDetails` 401/400, `TelegramUpdateDispatcher` +
  `TelegramUpdateWorker`; команды `/start`, `/help`, `/summary [дней]`,
  `/report [дней]` (1..90, по умолчанию 7/30) с проверкой allowlist по
  `telegram_user_id`; `SummaryTextFormatter`; `TelegramMessageSplitter`
  (чанки ≤ 4096); `TelegramBotMessenger` на Telegram.Bot 22.x (ретраи до 3
  попыток на 429/5xx/сеть, безопасный `TelegramApiException` без URL токена);
  `ReportDeliveryService` — XLSX-файл в чат (≤ 20 МиБ) или presigned-ссылка,
  фиксация `delivered_at`/`delivery_error`.
- Quartz-расписание отчётов: `daily-digest` (`Reports:Scheduling:DailyDigestCron`,
  `0 0 9 * * ?` — дайджест за предыдущий день МСК, 09:00 МСК), `weekly-report`
  (`WeeklyReportCron`, `0 0 9 ? * 2` — отчёт за прошлую неделю пн–вс,
  понедельник 09:00 МСК), `report-cleanup` (`ReportCleanupCron`,
  `0 45 3 * * ?`); всего 8 job'ов, часовой пояс `Sync:Scheduling:TimeZone`,
  валидация cron'ов при старте (`ReportsScheduling`), `Sync:Scheduling:Enabled=false`
  отключает всё расписание; `TelegramDigestService` рассылает дайджест и
  создаёт недельные отчёты каждому активному получателю.
- `scripts/seed-demo.sh` дополнительно печатает P&L-сводку и создаёт
  XLSX-отчёт через API, печатая presigned-ссылку.
- Спринт 4 (Telegram Mini App v1): план `docs/tasks/sprint-4.md`, ADR 0007.
- Auth-поток Mini App: `TokenStore` (JWT только в памяти),
  `AuthService` (single-flight вход по `initData` и переавторизация),
  `authInterceptor` (Bearer, тихая переавторизация по 401 с одним retry и
  переходом на `/error` при отказе, без циклов), `authGuard`, экран «Нет
  доступа» с кнопкой «Повторить»; вне Telegram — заглушка «Откройте
  приложение через Telegram», `/api/v1/auth/dev` фронтендом не используется.
- Тема Telegram и навигация: `TelegramService` применяет `themeParams` к
  `--tg-theme-*`, `data-theme`/`color-scheme`, обновляет тему по
  `themeChanged`, управляет `BackButton` и `disableVerticalSwipes`;
  Material 3-тема с системным fallback-стеком шрифтов; hash-роутинг с
  lazy-экранами, shell с нижней навигацией «Сводка / Отчёты / Настройки»,
  safe area, `start_param` (`summary`/`reports`/`settings`).
- Общий frontend-слой: типизированные `SummaryApi`, `ReportsApi`,
  `SettingsApi` и модели API, `problemTitle` для `ProblemDetails`, утилиты
  МСК-периодов (`7/30/90` дней, включительно, валидация `from <= to`),
  пайпы `appMoney`, `appPercent`, `appSignedPercent`, `appMskDate`,
  `appMskDateTime`, `PeriodSelector`, обёртка Chart.js (`ChartFactory` с
  `CHART_CONSTRUCTOR`, `LineChart` с обновлением данных и destroy), новая
  зависимость `chart.js` 4.6.4 (только lazy-чанк «Сводки»).
- Экран «Сводка»: пресеты и ручной период, фильтр «Все / WB / Ozon»,
  KPI-карточки (GMV, валовая прибыль и маржа, заказы, средний чек, COGS),
  предупреждение о неполной COGS, график по дням, разбивки по
  маркетплейсам, топ-20 SKU и категориям, блок недоступных метрик, экспорт
  XLSX с переходом на «Отчёты».
- Экран «Отчёты»: создание summary-отчёта, история со статусами, polling
  активных job'ов каждые 1.5 с с очисткой таймера, отметка доставки в чат,
  скачивание по presigned-ссылке только при её наличии.
- Экран «Настройки»: статус и сохранение/удаление токена WB и кредов Ozon
  (inline-подтверждение, очистка полей, `ProblemDetails`-ошибки), статус
  синхронизации WB/Ozon и ручной запуск `full`/`orders_stocks` с polling
  активного запуска; пояснение о будущих настройках allowlist/расписаний.
- Dev-помощники для локальной демонстрации Mini App без Telegram:
  `scripts/mini-app-dev-initdata.py` (валидный `initData` для
  Development-бота) и `scripts/mini-app-dev-harness.js` (имитация
  `window.Telegram.WebApp` в браузере; в сборку не входит).
- Спринт 5 (дашборды: ассортимент, стоки/OOS, реклама): план
  `docs/tasks/sprint-5.md`, ADR 0009, обновлённый реестр `docs/metrics.md`.
- Детерминированные калькуляторы и сервисы метрик: ассортимент (ABC по
  выручке/прибыли с накопленной долей до SKU, XYZ по популяционному CV
  дневных продаж, новинки по `products.created_at`, dead stock, доли и
  маржа), стоки (последний снимок дня, текущий остаток на конец периода,
  observed/OOS-дни, days of cover, оборачиваемость, упущенные продажи,
  стоимость остатка) и реклама (CTR, CPC, ДРР top-level и кампаний/SKU, ROAS,
  сравнение с предыдущим периодом, строки без товара в итогах/кампаниях);
  пороги `Metrics:Assortment:*`; реестр `GET /api/v1/metrics` дополнен
  `abc_class`, `xyz_class`, `days_of_cover`, `oos_days`,
  `lost_sales_estimate`, `turnover_days`, `ctr`, `cpc`, `ads`, `drr`, `roas`
  (последние три доступны, финансовые метрики остаются `available = false`).
- Миграция `AddSprint5Dashboards`: таблица `ad_stats_daily` с уникальным
  ключом `(account_id, stat_date, campaign_external_id, product_external_id)`
  и индексами `(account_id, stat_date)`/`(stat_date, marketplace)`,
  `sync_runs.ads_synced` и фильтры `category/sku/warehouse/campaign` в
  `report_jobs`; индексы и EXPLAIN-планы запросов дашбордов покрыты
  интеграционными тестами.
- API дашбордов (Bearer): `GET /api/v1/dashboard/assortment` (`category`,
  `sku`), `/stocks` (`category`, `sku`, `warehouse`), `/ads` (`category`,
  `sku`, `campaign`) с общими фильтрами периода/маркетплейса, валидацией
  `ProblemDetails` и `AsNoTracking`-репозиториями без N+1.
- Синхронизация рекламы: WB Adv (`/adv/v1/promotion/count`,
  `/adv/v3/fullstats`, `Integrations:Wb:AdvertBaseUrl`) и Ozon Performance
  (`/api/client/campaign`, `/api/client/statistics`,
  `Integrations:Ozon:PerformanceBaseUrl`, `PerformanceApiKey`); mock-данные
  30 дней (WB 3 кампании × 3 товара, Ozon 2 × 3), идемпотентный upsert,
  raw `wb.ads`/`ozon.ads`, пропуск Ozon без Performance-ключа и этапов с
  401/403 без остановки синхронизации; `counts.ads` и
  `freshness.adsSyncedAt` в `/api/v1/sync/status`. Mock-история остатков
  (`IWbStockHistoryProvider`/`IOzonStockHistoryProvider`) добавляет снимки
  за прошедшие дни при полной синхронизации.
- XLSX-отчёты типов `summary|assortment|stocks|ads`: фильтры отчёта
  сохраняются в `report_jobs`, `ReportProcessor` строит документ тем же
  сервисом метрик, `XlsxReportExporter` добавляет листы ассортимента («По
  SKU», «По дням»), стоков («По складам», «По SKU», «По дням») и рекламы («По
  кампаниям», «По SKU», «По дням»), метаданные и фильтры в строках 1–5.
- Mini App: навигация «Сводка / Дашборды / Отчёты / Настройки», хаб
  `/dashboards` и lazy-экраны `/assortment`, `/stocks`, `/ads` с общими
  фильтрами (период, маркетплейс, категория, SKU, склад/кампания), чипами,
  сбросом, отменой устаревших запросов (`switchMap`), ошибкой с повтором,
  drill-down, графиками и экспортом XLSX с текущими фильтрами; `BackButton`
  скрыт на корневых вкладках и возвращает на хаб/сводку, `start_param`
  поддерживает новые маршруты. `DashboardsApi`, пайпы `appCount`/`appDecimal`,
  формат серии графика `money|count` и `null`-точки; экран «Отчёты» создаёт
  отчёты всех четырёх типов с фильтрами и показывает их в списке;
  «Настройки» показывают счётчик рекламы и свежесть `adsSyncedAt`; в
  «Сводке» уточнено сообщение о несинхронизированных финансах.
- `scripts/seed-demo.sh` печатает счётчик рекламы и краткие итоги дашбордов
  ассортимента, стоков и рекламы за 30 дней.
- Спринт 6 (ИИ-слой v1): план `docs/tasks/sprint-6.md`, документация
  `docs/ai.md`, ADR 0010.
- AI-домен и расчёты в Core: `AiOptions`, `AiAskCommand/Result/Answer/Table`,
  `AiMessage`, `AiUsageRecord`, `IAiAssistant`, `IWeeklyInsightsGenerator`,
  `IAiUsageRepository`, `IAiMessageRepository`, `IReviewInsightsRepository`,
  `VarianceAnalysisService`/`VarianceAnalysisCalculator` (декомпозиция
  отклонений GMV/прибыли/заказов по SKU, категориям, МП, рекламе и OOS),
  `ReviewInsightsService`/`ReviewInsightsCalculator`/`ReviewTextSanitizer`
  (очистка URL/email/телефонов/`@`-упоминаний, ≤ 300 символов); unit-тесты
  variance, sanitizer, рейтингов и edge-кейсов.
- Персистенция AI: миграция `AddAiV1` (`ai_messages` с индексами
  `(user_id, created_at)`/`(created_at)` и `ai_usage` с уникальным
  `(user_id, usage_date)`), `AiRepository` с атомарным
  `TryConsumeQuestionAsync` (`INSERT ... ON CONFLICT ... WHERE question_count
  < limit RETURNING`) и `AddTokensAsync`; интеграционные тесты индексов,
  лимита, журнала и токенов.
- `MpAnalytics.Ai`: пакеты `Microsoft.Extensions.AI` 11.1.0 и
  `Microsoft.Extensions.AI.OpenAI` 11.1.0 (централизованные версии), `AddAi`
  с валидацией опций, live-адаптер DeepSeek (OpenAI-совместимый
  `/chat/completions`), детерминированный `MockChatClient`, версионируемые
  embedded-промпты `nlq-system.md`/`weekly-insights.md` с guardrails,
  `AiToolCatalog`/`AiToolSession` и 8 инструментов (`get_kpi`,
  `get_sales_by_sku`, `get_stock_health`, `get_ads_efficiency`,
  `explain_variance`, `get_reviews_summary`, `get_funnel`,
  `generate_report`) с JSON-контрактом `{available, summary, data, table?}`;
  `AiAssistant` (tool loop до `MaxToolIterations`, таймаут 30 с,
  `AiAnswerCache` на 500 записей с TTL, fallback `SummaryTextFormatter` +
  KPI-таблица, журнал `ai_messages`, токены `ai_usage`, логи событий
  2130–2135 без вопроса/ответа/секретов); mock/empty репозитории отзывов;
  unit-тесты и WireMock-контракт DeepSeek (endpoint, Authorization, system
  prompt, tools, tool-сообщение, usage).
- API: контракты `MpAnalytics.Contracts/Ai`, `POST /api/v1/ai/ask` (Bearer,
  валидация `ProblemDetails` 400, дневной лимит 429, fallback `200` без 5xx,
  логи 2140–2141), конфигурация `Ai:*` в `appsettings*.json`; интеграционные
  тесты API (401/400, mock-ответ/журнал/токены, период и МП по умолчанию,
  кэш, 429, disabled-fallback, WireMock live-контур, 500 провайдера); eval-набор
  из 24 русскоязычных вопросов (`AiEvalTests`, 24/24 совпадение чисел с
  детерминированным слоем).
- Telegram-бот и дайджест: команда `/ask <вопрос>` и свободный текст идут в
  `IAiAssistant` (`Context="telegram"`, 7 дней МСК, `NotifyChatId`), `/ask`
  без текста — подсказка, `/help` дополнен `/ask`, ответ форматируется
  `AiTextFormatter` с детерминированной таблицей, лимит/ошибки — понятные
  сообщения; недельный дайджест получает один ИИ-комментарий на рассылку
  (детерминированные факты variance + реклама + стоки, fallback при сбое,
  изоляция ошибок получателей, журнал `user_id=null`,
  `context=weekly_digest`); unit/интеграционные тесты бота и дайджеста.
- Mini App: `AiApi` и модели `AskAiRequest/Response`, `AiTable`, lazy-маршрут
  `/ai` (`AiChatPage` с приветствием, подсказками, контекстом из
  query-параметров, историей сессии, Enter/Shift+Enter, загрузкой, ошибкой с
  «Повторить», доступной таблицей с `caption`/`scope`/`tabular-nums`,
  метаданными `cached`/`fallback`/инструментов/остатка лимита, отменой
  запроса и защитой от двойной отправки), `AskAiButton` на «Сводке»,
  дашбордах ассортимента/стоков/рекламы и «Отчётах», пятая вкладка «ИИ»
  (5 колонок, компактные подписи на 375px), `start_param=ai`, скрытый
  `BackButton` на `/ai`, глобальные стили чата/кнопки для светлой и тёмной
  тем; Vitest-спеки страницы, API, кнопки, shell и страниц (141 тест).
- `scripts/seed-demo.sh`: шаг 7/7 — демо-вопрос `POST /api/v1/ai/ask`
  («Почему упала выручка?») с выводом инструментов, лимита, ответа и таблицы;
  README дополнен Sprint 6, endpoint, конфигурацией `Ai:*` и ограничениями.
- Спринт 7 (дашборды, алерты, импорт себестоимости): план
  `docs/tasks/sprint-7.md`, ADR 0011, обновлённые `docs/metrics.md`,
  `docs/ai.md` и README.
- Core: детерминированные сервисы и калькуляторы `FunnelMetricsService`,
  `ReviewsMetricsService` (кроме рейтинга и тем, sanitizer до API/AI/лога),
  `SearchMetricsService`, `FinanceMetricsService` (выручка, удержания,
  `net_revenue`, сверка `matched`/`mismatch`/`unavailable`, COGS, реклама,
  contribution margin и юнит-экономика по SKU), `SuppliesMetricsService`,
  `PricesMetricsService` (Ozon-конкуренты, честное отсутствие данных WB);
  unit-тесты граничных случаев и фильтров.
- Core: `AlertRule`/`AlertEvent`/`AlertRuleTypes` (9 типов), `AlertService`
  (валидация, кулдаун, оценка через метрики и `ISyncRunRepository`, доставка
  получателям, сохранение `deliveryError`), `AlertCheckRunner`/`AlertCheckGate`
  и `CostImport`/`CostImportService`/`ICostImportRepository`/
  `ICostImportFileReader` (частичный импорт, upsert `(sku, effective_from)`,
  последняя строка побеждает, журнал, лимиты 2 МиБ/5000 строк/200 ошибок);
  unit-тесты.
- Infrastructure: миграция `AddSprint7DashboardsAlerts` (таблицы
  `funnel_daily`, `reviews`, `questions`, `search_query_daily`,
  `finance_operations`, `supplies`, `competitor_prices`, `alert_rules`,
  `alerts`, `cost_imports`, новые колонки `sync_runs`, уникальные и
  поисковые индексы), EF-репозитории новых дашбордов, алертов и импорта,
  `ReviewInsightsRepository` поверх синхронизированных отзывов,
  `CostImportFileReader` (XLSX ClosedXML, CSV/1С с `;`/`,`/таб, BOM,
  UTF-8/Windows-1251) и XLSX-шаблон; интеграционные тесты на PostgreSQL.
- Интеграции WB/Ozon: mock- и live-источники воронки, отзывов, вопросов,
  поисковых запросов, финансовых операций, поставок и цен конкурентов Ozon;
  идемпотентный upsert, raw-слой, пропуск опциональных источников при
  401/403/404, счётчики и свежесть новых источников в `/api/v1/sync/status`;
  WireMock-тесты live-контрактов и интеграционные тесты синхронизации.
- API: `GET /api/v1/dashboard/{funnel,reviews,search,finance,supplies,prices}`,
  `/api/v1/alerts/rules` (CRUD), `POST /api/v1/alerts/check`,
  `GET /api/v1/alerts/events`, `POST /api/v1/costs/import`,
  `GET /api/v1/costs/imports`, `GET /api/v1/costs/import/template`;
  `MetricRegistry` с доступными финансовыми метриками и ссылкой на дашборд,
  пустой `notAvailable` сводки и пояснение в `SummaryTextFormatter`; лимит
  тела запроса `RateLimiting:MaxRequestBodyBytes` увеличен до 4 МиБ;
  `ProblemDetails` 400/404/409 и логи без секретов/ПДн.
- Отчёты: 10 типов (`summary`, `assortment`, `stocks`, `ads`, `funnel`,
  `reviews`, `search`, `finance`, `supplies`, `prices`), KPI/серии/таблицы
  новых дашбордов в документах и XLSX-листах; фильтры `category`/`sku`/
  `warehouse`; тесты экспортёра и отчётов.
- AI и бот: `get_funnel` на реальном `FunnelMetricsService`,
  `get_reviews_summary` на EF-отзывах, 10 типов в `generate_report`,
  обновлённые промпты/схемы/`MockChatClient`, факты воронки и отзывов в
  недельном дайджесте, eval-набор из 28 вопросов (28/28); команды бота
  `/alerts`, `/sync`, `/settings`, `/costs`, обновлённый `/help`.
- Jobs: `AlertCheckJob` с `[DisallowConcurrentExecution]`, секция
  `Alerts:Scheduling` (`Enabled`, `Cron=0 */15 * * * ?`, валидация с
  `Sync:Scheduling:TimeZone`), регистрация в расписании (9 задач),
  идемпотентный Dev-сид трёх правил (`Dev:SeedMockAlerts`).
- Mini App: общий `app-dashboard-filters`, расширение `LineChart` и
  `ChartValueFormat`, шесть новых страниц `/dashboards/funnel|reviews|search|
  finance|supplies|prices` (KPI, графики, таблицы, drill-down, экспорт XLSX,
  «Спросить ИИ»), хаб из 9 карточек, маршруты/`start_param`/`BackButton`;
  страница `/costs` (импорт с ошибками, шаблон, ручная форма, история,
  журнал); секция «Алерты» в `/settings`; новые типы и фильтры отчётов,
  обновлённые «Сводка» и «Настройки»; глобальные стили, 375px, light/dark,
  доступность; Vitest-спеки API, страниц, фильтров, shell и отчётов.
- `scripts/seed-demo.sh`: 9 шагов — синхронизация WB/Ozon с новыми
  счётчиками, каталог, P&L и все девять дашбордов, XLSX-отчёт, вопрос ИИ,
  импорт демо-CSV себестоимости с частичными ошибками, проверка алертов и
  постановка `/help` в webhook бота.
- Полный стек в Docker Compose (ADR 0012): сервисы `api` и `web` добавлены в
  `compose.yaml` рядом с `postgres` и `s3` (healthcheck, `depends_on`,
  публикация только на `127.0.0.1`, dev-значения по умолчанию с override через
  `.env`); backend `Dockerfile` — многоступенчатая сборка
  `sdk:10.0-alpine` → `aspnet:10.0-alpine` с восстановлением NuGet до копирования
  исходников, BuildKit cache-mount, publish без apphost/PDB, `tzdata`/`icu-libs`
  и запуском под `$APP_UID`; `web/Dockerfile` — `node:24.15.0-alpine` с
  кэшируемым `npm ci` → `nginx:1.29-alpine` с раздачей статики и proxy
  `/api/`, `/health`, `/openapi/`; корневой `.dockerignore`; обновлённые
  `.env.example`, `scripts/dev-up.sh` и CI-job сборки/запуска/smoke-проверки
  compose-стека; README и ADR 0012.
- S3: опция `Storage:PublicEndpoint` (fallback на `Endpoint`) — API ходит в
  хранилище по внутреннему адресу, а presigned-ссылки подписывает отдельным
  S3-клиентом на внешний адрес (`S3_PUBLIC_ENDPOINT` в compose); валидация
  опции и unit-тесты presign/fallback/валидации.
- Спринт 8 (v1.0, ADR 0013): план `docs/tasks/sprint-8.md`, отчёт приёмки
  `docs/acceptance.md`, production-артефакты `deploy/` (`compose.prod.yaml` с
  PostgreSQL/API/web во внутренней сети, one-shot `migrate`, Caddy TLS/HSTS,
  внешним S3, обязательными `${VAR:?}` и ротацией логов; `Caddyfile`;
  `env/production.env.example`; `runbook.md`).
- Аудит действий: миграция `AddAuditLog`, таблица `audit_log` (`Guid` v7,
  индексы по времени и actor), `AuditLogEntry`/`IAuditLogRepository`,
  `AuditLogger`; записываются входы Telegram/dev (успех/отказ/ошибка), токены
  WB/Ozon, себестоимость и импорт, CRUD алертов, создание отчёта и мутации
  каталога; чтение `GET /api/v1/audit?limit=` (Bearer, 1..200). Секреты,
  `initData`, JWT и ПДн в журнал не попадают.
- Наблюдаемость: `RequestContextMiddleware` с валидируемым/генерируемым
  `X-Correlation-Id`, `TraceIdentifier`, scope `CorrelationId` в JSON-логах
  (`IncludeScopes=true`), структурированная запись на запрос без query string;
  API-заголовки `X-Content-Type-Options`, `Referrer-Policy`, `Cache-Control:
  no-store` для `/api/*`.
- Production-режимы API: CLI `--migrate` (EF-миграции) и
  `--allow-user <username>` (идемпотентный bootstrap allowlist с аудитом);
  production-валидация отклоняет development-заглушки Telegram/JWT/
  TokenEncryptionKey/Storage/AI; `/openapi/` и `/api/v1/auth/dev` в Production
  не регистрируются.
- CSP/security: nginx `Content-Security-Policy` (`script-src 'self'
  https://telegram.org`, `style-src 'self' 'unsafe-inline'`, `frame-src`/
  `frame-ancestors` с Telegram, `object-src 'none'`, `base-uri 'self'`,
  `form-action 'self'`), `Permissions-Policy`, прокси `/telegram/webhook`,
  скрытие дублирующихся заголовков API; production-сборка Angular с
  `inlineCritical: false` (в `index.html` нет inline-скриптов);
  `scripts/check-security-headers.sh`.
- Бэкапы/восстановление: `scripts/backup-db.sh` (`pg_dump -Fc`, проверка
  `pg_restore --list`, SHA-256, права 600, retention 14 дней),
  `scripts/restore-db.sh` (`--yes`, checksum, `--clean --if-exists
  --exit-on-error`), `scripts/verify-backup.sh` (восстановление во временную
  БД, проверка миграций/ключевых таблиц), `scripts/lib/backup-common.sh`,
  `.gitignore` для `backups/`, `deploy/env/*.env`.
- Нагрузка и CI: `scripts/load-check.py` (p95 всех дашбордов, `/summary`,
  e2e XLSX, AI-ответ), security-job с NuGet/npm audit, CodeQL workflow,
  Dependabot для Docker; CI compose-job валидирует prod-compose и Caddyfile,
  проверяет CSP-заголовки, seed, load smoke, backup и verify.

### Fixed

- По итогам UI/UX-аудита Mini App: заголовки секций карточек на «Сводке» и
  девяти дашбордах переведены в `h2`; ошибка периода связана с полями через
  `aria-describedby`; подтверждение и отмена удаления правила алерта
  управляют фокусом; загрузка настроек объявляется через `role="status"`,
  чипы активных фильтров получили `role="group"`, декоративные спиннеры —
  `aria-hidden="true"`; цвета для canvas-графика нормализуются в `rgb`,
  тёмные токены применяются и при системной тёмной теме вне Telegram,
  исправлен контраст оранжевой серии и `--app-success` на тёмном фоне;
  добавлены единый видимый `:focus-visible`, `scroll-padding` под липкие
  шапку/навигацию, `touch-action: manipulation` и минимальный размер
  ссылок-кнопок.
- Development-сборка Angular использует `outputHashing: all`, чтобы после
  пересборки контейнера `web` браузер не получал старые `main.js`/`styles.css`
  из кэша nginx.
- По итогам устранения Medium/Low-ревью (ADR 0015): атомарный аудит мутаций
  (`AuditTransactionMiddleware`) и централизованная запись `report.created`
  в `ReportService`; сохранение события/cooldown алерта до доставки и
  проверка явного `chatId` по allowlist; атомарные `TryStart`/`TryFail`
  отчётов, добор недоставленных уведомлений и защита от зависания в
  `queued`/`running`; пакетный импорт COGS одним запросом и лимиты
  zip-записей/распакованного размера/строк/колонок; точное сравнение SKU и
  границы дат 2000–2100; строгая production-валидация HTTPS/Mock/placeholder;
  батчевая очистка `raw_payloads`, S3 без копии буфера и ограничение
  auto-fit XLSX; исправления Mini App: гонки ответов costs/settings/алертов,
  пагинация таблиц по 20 строк, ось `y1`/тема/стабильные ключи/интервалы
  подписей графиков, доменные селекторы и URL-состояние отчётов, компактный
  контекст ИИ с фильтрами (≤ 64 символов), доступность форм/фокуса/ошибок,
  форматирование чисел и дат, same-origin JWT, обновление `maxDate` после
  полуночи МСК, перенос KPI на узких экранах; `--bind-user`, отзыв JWT при
  деактивации, отказ будущего `auth_date`, MSK-даты парсера, недоверенные
  результаты инструментов LLM и маскирование карт/длинных чисел в отзывах;
  разделение dev/prod Compose и защита dev-стека, ротация логов,
  `command: ["--migrate"]`, исправления backup/restore/verify и load-check,
  точные проверки CSP-заголовков, SHA-пиннинг Actions, NuGet cache, CodeQL
  v4, Dependabot для Docker и immutable-кэш nginx.
- По итогам повторного ревью v1.0 (ADR 0014): зависшие sync-раны при
  исключении раннера/воркера; МСК-даты себестоимости; фильтры `category`/`sku`
  в summary-отчётах и сводке; COGS по артикулу товара при пустом
  `vendor_code` продажи; реконсиляция рекламных строк без дублей после
  маппинга товара; запрет смены типа правила алерта (`400`); потокобезопасные
  Ozon/WB rate limiter'ы; golden-числа `expectedNumbers` в AI-eval; контекстный
  `BackButton` со стеком навигации (скрыт только на `/summary` и
  `/dashboards`, `/ai` возвращает назад); сортировка таблиц SKU ассортимента,
  остатков и финансов с `aria-sort`; скачивание XLSX через
  `Telegram.WebApp.openLink` с ошибкой и ручной ссылкой при блокировке popup;
  гонка переавторизации при запоздавшем 401; контрастные токены подсказок и
  границ.
- По итогам ревью (ADR 0008): восстановление зависших `sync_runs` и
  `report_jobs` при старте во всех окружениях; Telegram-бот обрабатывает
  только приватные чаты; ограниченные очереди диспетчеров с `503` при
  переполнении и переводом незавершённых задач в `failed` при остановке хоста;
  индексы `AddMetricsAndSyncIndexes` под фильтры сводки, свежесть и статус
  синхронизации; очистка `ChangeTracker` и постраничная запись Ozon-постингов;
  сводка за один проход с кэшем COGS; `/sync/status` — не более двух SQL-
  запросов без загрузки секретов; presigned-ссылки отчётов только в
  `GET /api/v1/reports/{id}`; retention снимков `Sync:SnapshotRetentionDays`;
  frontend: отмена подписок и polling при destroy, сброс устаревшей сводки и
  отмена запросов при невалидном периоде (календарные даты, 366 дней, не позже
  сегодня МСК), экспорт по показанным фильтрам, актуальный статус аккаунта и
  перезагрузка карточки синхронизации в «Настройках», тема/форматирование/
  доступность графика и таблиц.

### Security

- По итогам устранения Medium/Low-ревью (ADR 0015): проверка активного
  пользователя `allowed_users` при валидации JWT и отказ `auth_date` в
  будущем (> 5 мин); `--bind-user` против занятия username; allowlist для
  `chatId` алертов; дедупликация `update_id` вебхука; запрет HTTP/Mock/
  placeholder в production-конфигурации; маркировка `"untrusted": true` для
  результатов инструментов LLM и маскирование номеров карт/длинных чисел в
  отзывах; TTL presigned-ссылок 1 час; `no-new-privileges` и ограниченный
  `AllowedHosts`; checksum/свободное место/очистка осиротевших temp-БД в
  backup/restore/verify; защита от запуска dev-стека рядом с production.
- По итогам повторного ревью v1.0 (ADR 0014): API доверяет
  `X-Forwarded-For`/`X-Forwarded-Proto` только от одного непосредственного
  прокси (nginx формирует одиночные заголовки через `map`, API —
  `ForwardLimit=1` с очищенными известными прокси/сетями); `restore-db.sh`
  требует остановленные `api`/`web` (или явный `--force`), снимает
  safety-дамп с checksum и восстанавливает БД одной транзакцией с
  `--exit-on-error`; `.dockerignore` исключает `.env*`, `deploy/`, `backups/`
  и дампы.
- По итогам ревью (ADR 0008): rate limiting для auth/webhook/API (`429
  ProblemDetails`), лимит тела запроса (`413 ProblemDetails`), лимит длины
  `initData` 16 КиБ до разбора/HMAC, `429`/`503` при перегрузке очередей;
  Telegram-бот игнорирует не-приватные чаты; зависшие работы восстанавливаются
  во всех окружениях; presigned-ссылки списка отчётов не генерируются.

### Changed

- По итогам UI-ревью Playwright (P3): в «Себестоимости» нативный
  `input[type=file]` с английским «Choose File / No file chosen» заменён
  локализованной кнопкой `.costs-file-picker` и именем выбранного файла; в
  «Настройках» формы Wildberries и Ozon обёрнуты в `<form>` (submit по
  `Enter`), секретные поля получили `autocomplete="new-password"` и
  username-поле для password-менеджеров; из `Permissions-Policy` в nginx
  удалён устаревший `interest-cohort`; консоль браузера без verbose-
  предупреждений; frontend — 248 тестов.
- По итогам UI-ревью Playwright (P2): график перерисовывается при живой смене
  системной темы вне Telegram (`TelegramService` слушает
  `prefers-color-scheme`); поля дат получили доступные имена «Дата начала»/
  «Дата окончания»; hover неактивного пресета периода использует
  `--chip-hover-bg` и отличается от активного; невалидный период больше не
  скрывает последнюю сводку, а ошибка вынесена отдельной строкой под
  контролами; фильтры ограничены `--layout-filter-field-max` (320px), сетки
  KPI и хаба избавлены от orphan-карточек (`dashboard-kpi-grid--seven`, 3
  колонки хаба и KPI сводки на планшетах); «Финансы» показывают контекстное
  пустое состояние с активными фильтрами и сбросом, блокируют экспорт без
  данных; у SKU-фильтра появилась подсказка «Нажмите Enter, чтобы применить»;
  frontend — 246 тестов.
- По итогам UI-ревью Playwright (P1): исправлен hover заполненной
  `.destructive-button` — добавлены компонентные токены
  `--button-danger-hover-bg`/`--button-danger-active-bg`, hover больше не
  применяет `danger-soft` к filled-кнопкам; `ScrollHintDirective` показывает
  подсказку о горизонтальной прокрутке таблиц только при реальном
  переполнении на всех ширинах, включая desktop; помощь импорта
  себестоимости вынесена в `.costs-import-hint` и всегда видна; frontend —
  242 теста.
- Дизайн-система аналитических экранов (ADR 0018): добавлены трёхслойные
  токены `web/design-tokens.json` (primitive → semantic → component) и
  генератор `npm run tokens:generate` → `web/src/design-tokens.css`; светлая/
  тёмная тема через `color-scheme`/`light-dark()`, Telegram-переменные
  `--tg-theme-*` поверх semantic-слоя и bridge `--app-*` для runtime графиков.
  Все экраны (shell, сводка, девять дашбордов, отчёты, себестоимость,
  настройки, ИИ-чат) переведены на токены: единые KPI, плотные таблицы с
  фоном заголовка, sticky-первой колонкой и hover-строкой, статусы/алерты с
  контрастом ≥ 4.5:1, состояния полей/кнопок, focus-ring, reduced-motion.
  Добавлена документация `docs/design-system.md`; `docs/PLAN.md` обновлён
  (FR-11.7, история 1.8), индекс ADR дополнен 0018. `LineChart` резолвит
  CSS-токены серий через probe; frontend — 238 тестов, сборка без
  предупреждений бюджета стилей.
- Широкоэкранная адаптивная компоновка Mini App (ADR 0017): с 1024px —
  верхняя шапка, боковая навигация 240px и контент до 1440px, горизонтальные
  фильтры и селектор периода, двухколоночная форма отчётов, ограничение
  ширины AI-чата и таблиц; с 1200px — двухколоночные «Настройки» и
  «Себестоимость». Мобильная/планшетная раскладка (< 1024px), `BackButton` и
  safe area не изменены; desktop- и mobile-навигации разделены в DOM для
  совпадения визуального и клавиатурного порядка, KPI-значения не
  разрываются на desktop, поля дат не перекрываются, таблица себестоимости
  помещается на 1440px. Обновлены `docs/PLAN.md` (FR-11.4, история 1.7) и
  индекс ADR; frontend — 238 тестов.
- В development-сборке Angular вне Telegram автоматически открывается полный
  интерфейс: `App`/`authGuard` не требуют `isMiniApp`, `AuthService` и
  `authInterceptor` входят и переавторизуются через Development-only
  `POST /api/v1/auth/dev` без проверки `initData`/allowlist (ADR 0016);
  environment заменяется на production через `fileReplacements`, поэтому
  `npm run build` и `deploy/compose.prod.yaml` сохраняют строгую проверку и
  заглушку вне Telegram. `web/Dockerfile` принимает
  `ANGULAR_CONFIGURATION`, локальный `compose.yaml` собирает `development`;
  dev-сборка использует `index.development.html` без внешнего Telegram SDK,
  чтобы запуск не блокировался недоступностью telegram.org. Обновлены
  `docs/PLAN.md` (FR-1.6, история 1.6), README и ADR 0016.
- `docs/PLAN.md` обновлён до версий 1.4–1.6: TTL presigned-ссылок 1 ч
  (FR-9.2), формат отображаемых дат `дд.мм.гггг` в разделе 2 и NFR-8 (API/БД
  остаются ISO `yyyy-MM-dd`); добавлены ADR 0015 и запись в индексе ADR,
  актуализированы README, `deploy/runbook.md`, `docs/ai.md` и
  `docs/acceptance.md`; dev/prod Compose разделены по именам проектов и
  томам; nginx кэширует хешированные ассеты как `immutable`; backend-тесты —
  570 unit + 271 integration, frontend — 238 тестов.
- По итогам ревью (ADR 0008): `GET /api/v1/reports` больше не возвращает
  presigned-ссылки; `SyncStatusService` отдаёт лёгкий `SyncAccount` без кредов;
  `PeriodSelector` и `SummaryPage` используют строгую валидацию периода;
  `formatMoney` — неразрывные пробелы и типографский минус, добавлен
  `formatCompactMoney`; график получает цвета темы и текстовую таблицу
  значений; таблицы сводки — `caption`/`scope`, закреплённые колонки и
  ellipsis.
- `docs/PLAN.md` обновлён до версии 1.3 (статус v1.0, production-деплой,
  бэкапы, аудит/CSP и приёмка, ADR 0013); добавлены `deploy/runbook.md`,
  `docs/acceptance.md`; README и ADR-индекс актуализированы.
- По итогам повторного ревью v1.0 добавлен ADR 0014 (семантика
  мультиаккаунтности и устойчивость/безопасность/Mini App); `docs/ai.md`
  актуализирован по golden-числам eval, `BackButton` и скачиванию XLSX.

### Changed

- Локальное S3-хранилище — Silo вместо MinIO (ADR 0002); `docs/PLAN.md`
  обновлён до версии 1.1.

### Security

- Проверка `initData` с constant-time сравнением HMAC, ограничением возраста
  `auth_date` и кодом ответа 401/403 без раскрытия деталей.
- JWT-ключ в Production обязателен и задаётся через окружение; в Development
  используется эфемерный ключ; `initData`, токены и персональные данные не
  логируются.
- Зафиксированы `Microsoft.Bcl.Cryptography` 10.0.16 (устранение
  high-severity advisory в транзитивной зависимости) и
  `Microsoft.EntityFrameworkCore.Relational` 10.0.16 (согласование версий).
- Токен WB хранится только в зашифрованном виде (AES-256-GCM, случайный
  nonce, AAD версии формата); ключ шифрования в Production обязателен и
  задаётся через окружение. Токен не возвращается API и не попадает в логи
  (покрыто тестами); сообщения ошибок WB-клиента и `sync_runs` не содержат
  токен.
- Креды Ozon (`Client-Id`, `Api-Key`, `PerformanceApiKey`) хранятся только
  зашифрованными тем же AES-256-GCM; не возвращаются API (только
  `hasPerformanceKey`), не попадают в логи, ответы ошибок, сообщения
  `sync_runs` и `raw_payloads` (покрыто тестами). Пустые/отклонённые ключи и
  недоступность Ozon API не затирают сохранённые креды.
- Секрет вебхука Telegram сравнивается constant-time по SHA-256; неверный
  секрет → 401 без логирования присланного значения. Логи бота не содержат
  bot token, webhook secret, текст сообщения, `chat_id` и `telegram_user_id`
  (покрыто тестами); ошибки Telegram API заменяются безопасным
  `TelegramApiException` без внутреннего исключения и URL с токеном.
- Ключи S3 (`Storage:AccessKey`/`SecretKey`) в Production обязательны и
  задаются через окружение; ошибки хранилища оборачиваются в `StorageException`
  без секретов. Presigned-ссылки на отчёты выдаются только для `succeeded` и
  неистёкших job'ов с ограниченным TTL (24 часа по умолчанию).
- Новые внешние пакеты с централизованными версиями: `ClosedXML` 0.105.1,
  `AWSSDK.S3` 4.1.100.2, `Telegram.Bot` 22.10.5.2; `chart.js` 4.6.4
  (frontend, `web/package.json`).
- Mini App: `initData` и JWT хранятся только в памяти — не пишутся в
  `localStorage`/`sessionStorage`, URL и логи; переавторизация single-flight
  без шторма запросов и циклов retry; после её отказа сессия очищается. Поля
  токена WB и ключей Ozon очищаются после сохранения, удаление требует
  подтверждения, секреты не возвращаются API и не логируются.
