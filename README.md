# MP Analytics

Telegram-бот и Telegram Mini App для аналитики продавца на Wildberries и Ozon:
дашборды, отчёты XLSX, алерты и ИИ-аналитика.

Спецификация — [docs/PLAN.md](docs/PLAN.md). Значимые решения —
[docs/adr/](docs/adr/), планы задач — [docs/tasks/](docs/tasks/).

## Возможности

- **Единая аналитика Wildberries и Ozon** — подключение аккаунтов с
  шифрованным хранением токенов, синхронизация каталога, цен, остатков,
  заказов, продаж, рекламы, финансов, воронки, отзывов, поисковых запросов,
  поставок и цен конкурентов в ручном и фоновом режимах; mock-режим для
  локального запуска без реальных ключей.
- **Дашборды** — «Сводка» с P&L и сравнением периодов и хаб из девяти
  дашбордов: ассортимент (ABC/XYZ, dead stock, новинки), стоки (days of
  cover, OOS), реклама (CTR/CPC/ДРР/ROAS), воронка, отзывы и вопросы, поиск,
  финансы (contribution margin и сверка), поставки, цены и конкуренты;
  фильтры, графики, сортировка, drill-down и экспорт.
- **Отчёты XLSX** — 10 типов отчётов, асинхронная генерация, хранение в
  S3-совместимом хранилище с presigned-ссылками, история, скачивание в Mini
  App, доставка через Telegram-бота и дайджесты по расписанию.
- **ИИ-ассистент** — DeepSeek через `IChatClient` (и детерминированный mock),
  tool calling по детерминированному слою метрик, контекст экрана, дневной
  лимит, кэш и fallback; числа считает Core, а не LLM.
- **Алерты и себестоимость** — девять типов правил с кулдауном, доставкой в
  Telegram и журналом; импорт COGS из XLSX/CSV/1С и ручная история по SKU.
- **Telegram-бот и Mini App** — команды `/start`, `/summary`, `/report`,
  `/ask`, `/alerts`, `/sync`, `/settings`, `/costs` и свободный текст для ИИ;
  Mini App на Angular 22 с мобильной и широкоэкранной адаптивной вёрсткой,
  темой Telegram, `BackButton`, deep-link и dev-входом вне Telegram.
- **Эксплуатация** — аудит действий, health-check, OpenAPI, rate limiting,
  security headers/CSP, production Compose с Caddy TLS, резервное копирование
  и восстановление, нагрузочная проверка, CI/CodeQL/Dependabot.

## Текущее состояние

Спринт 0: монорепозиторий, локальный стенд (PostgreSQL + S3), скелет .NET 10
API с health-check и OpenAPI, миграция `allowed_users`, валидация Telegram
`initData`, allowlist + JWT + dev-auth, скелет Angular 22 с заглушкой
«Сводка», CI.

Спринт 1: коннектор Wildberries — шифрованное хранение токена (AES-256-GCM),
валидация/замена/удаление через `/api/v1/settings/wb/token`, каталог, цены,
остатки, заказы и продажи, журнал `sync_runs`, raw-слой с TTL 90 дней,
ручная синхронизация и статус (`POST /api/v1/sync`, `GET /api/v1/sync/status`),
Quartz-расписание (полная — ежедневно, заказы/остатки — каждые 30 минут в
рабочие часы МСК), mock-режим с 30-дневными фикстурами.

Спринт 2: Ozon-коннектор — шифрованное хранение `Client-Id` + `Api-Key` (и
опционального ключа Performance), API `/api/v1/settings/ozon/credentials`,
live-клиент Seller API (общий с WB HTTP retry/backoff) и детерминированный
mock-клиент, синхронизация каталога/цен/остатков/отправлений FBO/FBS через
обобщённый `ISyncRunner` (`POST /api/v1/sync` и `GET /api/v1/sync/status` с
параметром `marketplace`), Quartz-расписание для Ozon; единый каталог WB+Ozon
(`product_links`, `product_link_history`) с автосопоставлением по артикулу и
баркоду, ручным подтверждением/разъединением/связкой и API
`/api/v1/catalog`; COGS-модель (`cost_history`) с историей версий по SKU и API
`/api/v1/costs`. В Development после `./scripts/seed-demo.sh` в БД лежат
данные WB и Ozon за 30 дней, 11 привязок каталога предложено автоматически.

Спринт 3: детерминированный семантический слой метрик ([docs/metrics.md](docs/metrics.md),
реестр `GET /api/v1/metrics`, МСК-периоды, расчёт P&L в Core по минимальным
проекциям), сводка `GET /api/v1/dashboard/summary` (периоды, маркетплейсы,
дни, SKU, категории, сравнение с предыдущим периодом; финансовые и рекламные
метрики помечены недоступными), количество единиц в позициях заказов и продаж
(миграция `AddLineQuantities`), S3-хранилище отчётов (`IFileStorage` /
`S3FileStorage`, lifecycle `reports/` 30 дней, presigned-ссылки), XLSX-отчёты
(`ClosedXML`, 4 листа), асинхронная очередь отчётов (`report_jobs`, миграция
`AddReportJobs`, `POST/GET /api/v1/reports`, очистка истёкших),
Telegram-бот (`POST /telegram/webhook`, команды `/start`, `/help`,
`/summary [дней]`, `/report [дней]`, доставка XLSX-файла в чат или ссылкой при
размере > 20 МиБ) и Quartz-расписание дайджеста (09:00 МСК), недельного
отчёта (понедельник 09:00 МСК) и очистки отчётов. В Development засеваются
mock-COGS для 14 SKU (`Dev:SeedMockCosts`).

Спринт 4: Telegram Mini App v1 — вход по `initData` → JWT только в памяти
(`TokenStore`, `AuthService` с single-flight входом/переавторизацией,
`authInterceptor` с одним retry по 401 и переходом на `/error` при отказе,
`authGuard`, экран «Нет доступа»), тема Telegram (`--tg-theme-*`,
`data-theme`, `color-scheme`, событие `themeChanged`), hash-роутинг с
lazy-экранами, shell с нижней навигацией, `BackButton`, safe area и
deep-link через `start_param`; экран «Сводка» (пресеты 7/30/90 дней и ручной
период, фильтр WB/Ozon, KPI и P&L, график Chart.js, таблицы по
маркетплейсам/SKU/категориям, предупреждение о неполной COGS, недоступные
метрики, экспорт XLSX), «Отчёты» (создание summary-отчёта, polling, история,
presigned-скачивание) и «Настройки» (токен WB, креды Ozon, статус и ручной
запуск синхронизации WB/Ozon). Вне Telegram — заглушка «Откройте приложение
через Telegram». Единственная новая npm-зависимость — `chart.js`. По итогам
ревью добавлены миграция индексов `AddMetricsAndSyncIndexes`, rate limiting и
лимиты запросов, оптимизация статуса/сводки/памяти синхронизации и правки
frontend (ADR 0008).

Спринт 5: дашборды ассортимента, стоков и рекламы (ADR 0009,
[docs/metrics.md](docs/metrics.md)). Детерминированные калькуляторы ABC/XYZ,
dead stock, новинок, days of cover, OOS-дней, оборачиваемости, упущенных
продаж, CTR/CPC/ДРР/ROAS в Core; API `GET /api/v1/dashboard/{assortment,stocks,ads}`
с фильтрами (период, маркетплейс, категория, SKU, склад/кампания) и
`ProblemDetails`; миграция `AddSprint5Dashboards` (`ad_stats_daily`, фильтры
отчётов, `ads_synced`) и индексы под запросы дашбордов; синхронизация рекламы
WB Adv и Ozon Performance (mock + live, raw `wb.ads`/`ozon.ads`, пропуск
401/403 и отсутствия `PerformanceApiKey`, счётчик `ads` и `adsSyncedAt`),
mock-история остатков за прошедшие дни; XLSX-отчёты типов
`summary|assortment|stocks|ads` с фильтрами; Mini App — вкладка «Дашборды»,
хаб и три дашборда с фильтрами, графиками, drill-down и экспортом XLSX,
числовые оси/`null`-точки графика, пайпы `appCount`/`appDecimal`.
Метрики `ads`, `drr`, `roas` стали доступными; финансовые метрики остаются
недоступными до синхронизации финансовых отчётов (спринт 7).

Спринт 6: ИИ-слой v1 ([docs/ai.md](docs/ai.md), ADR 0010) — провайдер
DeepSeek через `Microsoft.Extensions.AI` (`IChatClient`) и детерминированный
`MockChatClient` без ключа; 8 инструментов tool calling (`get_kpi`,
`get_sales_by_sku`, `get_stock_health`, `get_ads_efficiency`,
`explain_variance`, `get_reviews_summary`, `get_funnel`, `generate_report`),
которые считают числа через Core и возвращают готовую таблицу; оркестратор
`AiAssistant` с атомарным дневным лимитом 50 вопросов (МСК) в `ai_usage`,
in-memory кэшем, таймаутом 30 с, tool loop, fallback на детерминированную
KPI-сводку, журналом `ai_messages` и учётом токенов; миграция `AddAiV1`;
API `POST /api/v1/ai/ask`; Telegram-бот — `/ask <вопрос>` и свободный текст,
недельный дайджест с ИИ-комментарием; Mini App — экран `/ai` с контекстом
экрана, историей, таблицами и кнопкой «Спросить ИИ» на аналитических экранах,
пятая вкладка «ИИ», `start_param=ai`; eval-набор из 24 вопросов (числа
совпадают с детерминированным слоем на 100%) и WireMock-контракт DeepSeek.
Отзывы в Mock-режиме синтетические, в Live — `available=false` до спринта 7;
воронка честно недоступна до спринта 7.

Спринт 7: шесть новых дашбордов и юнит-экономика ([docs/metrics.md](docs/metrics.md),
ADR 0011) — воронка, отзывы и вопросы, поисковые запросы, финансы/сверка/
contribution margin, поставки и приёмка, цены и конкуренты Ozon; синхронизация
новых источников WB/Ozon (mock + live, опциональные источники пропускаются при
401/403/404), поля счётчиков и свежести в `/api/v1/sync/status`, миграция
`AddSprint7DashboardsAlerts` (10 таблиц и колонки `sync_runs`); API
`GET /api/v1/dashboard/{funnel,reviews,search,finance,supplies,prices}`,
`/api/v1/alerts` (правила, проверка, журнал), импорт себестоимости
`POST /api/v1/costs/import`, `GET /api/v1/costs/imports`,
`GET /api/v1/costs/import/template` (XLSX/CSV/1С, шаблон, журнал, частичный
импорт, лимиты 2 МиБ/5000 строк); правила алертов девяти типов с кулдауном,
доставкой в Telegram, журналом и Quartz-задачей `alert-check` (по умолчанию
каждые 15 минут, секция `Alerts:Scheduling`), dev-сид трёх правил
(`Dev:SeedMockAlerts`); финансовые метрики `commission`/`logistics`/`storage`/
`acquiring`/`net_revenue`/`contribution_margin` стали доступными, сводка P&L
остаётся валовой; XLSX-отчёты всех 10 типов; ИИ-инструменты `get_funnel` и
`get_reviews_summary` используют синхронизированные данные, eval-набор — 28
вопросов, бот получил `/alerts`, `/sync`, `/settings`, `/costs`; Mini App —
хаб из 9 дашбордов и шесть новых экранов с общим фильтром, `/costs`, секция
«Алерты» в `/settings`, новые типы отчётов и `start_param`. Загрузка файлов
через Telegram-бота вне объёма (webhook принимает только текст); для WB цены
конкурентов недоступны и показываются честно.

Спринт 8 (v1.0): аудит действий (`audit_log`, `GET /api/v1/audit`, входы,
настройки, себестоимость, алерты, отчёты и привязки каталога), correlation id
(`X-Correlation-Id` во входящих/исходящих запросах, scope в JSON-логах и одна
структурированная запись на запрос), API security headers; production-артефакты
в `deploy/` (`compose.prod.yaml` с one-shot `migrate`, Caddy TLS/HSTS,
`env/production.env.example`, `runbook.md`), CLI-режимы API `--migrate`,
`--allow-user <username>` и `--bind-user <username> <telegram_id>` (строгая
предварительная привязка Telegram ID), запрет dev-заглушек секретов и отключение OpenAPI в
Production; CSP и `Permissions-Policy` в nginx, отключённый `inlineCritical`
(production `index.html` без inline-скриптов), прокси `/telegram/webhook`;
скрипты бэкапа/восстановления/проверки (`backup-db.sh`, `restore-db.sh`,
`verify-backup.sh`: custom dump, SHA-256, retention 14 дней, проверенное
восстановление), нагрузочная проверка `scripts/load-check.py`, проверка
заголовков `scripts/check-security-headers.sh`, CI security-job и CodeQL,
отчёт приёмки [docs/acceptance.md](docs/acceptance.md) (ADR 0013).

По итогам повторного ревью v1.0 (ADR 0014): зафиксирована семантика
мультиаккаунтной агрегации и дедупликация заказов по `order_id`; закрыты
зависания sync-ранов, фильтры summary-отчётов, МСК-даты COGS, fallback
артикула, дубли рекламных строк, неизменяемость типа алерта, гонки rate
limiter'ов, golden-числа AI-eval; ужесточены forwarded headers, восстановление
БД и `.dockerignore`; в Mini App — контекстный `BackButton`, сортируемые
таблицы с `aria-sort`, скачивание XLSX через Telegram `openLink`, защита от
запоздавшего 401 и контрастные токены.

После релиза v1.0 (ADR 0014–0018): в Development вне Telegram автоматически
открывается полный интерфейс через `/api/v1/auth/dev` (ADR 0016); пройден
UI/UX-аудит доступности, тёмного контраста и мобильной вёрстки; добавлена
широкоэкранная адаптивная компоновка Mini App с боковой навигацией и
двухколоночными экранами (ADR 0017); внедрена дизайн-система аналитических
экранов с трёхслойными токенами, светлой/тёмной темой, Telegram-переменными
и документацией [docs/design-system.md](docs/design-system.md) (ADR 0018).

## Стек

| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql, JWT Bearer, Quartz.NET, AES-256-GCM, ClosedXML, AWSSDK.S3, Telegram.Bot |
| БД | PostgreSQL 17 |
| Файлы | S3-совместимое хранилище; локально Silo (см. ADR 0002) |
| Frontend | Angular 22, Angular Material, Chart.js, Vitest, ESLint, Prettier, hash-роутинг |
| Тесты | xUnit, Testcontainers, WireMock.Net; Playwright — в следующих спринтах |
| Инфраструктура | Docker Compose, Caddy, GitHub Actions, Dependabot, CodeQL |

## Структура

```
docs/
  PLAN.md               спецификация (источник правды)
  design-system.md      дизайн-система аналитических экранов
  adr/                  архитектурные решения
  tasks/                планы задач и спринтов
backend/
  MpAnalytics.sln
  src/MpAnalytics.Api/            хост, REST API, auth, webhook бота, health, OpenAPI
  src/MpAnalytics.Core/           домен, initData, allowlist, метрики, отчёты, бот
  src/MpAnalytics.Infrastructure/ EF Core, PostgreSQL, S3, XLSX, Telegram, миграции
  src/MpAnalytics.Ai/             DeepSeek/Mock IChatClient, tool calling, промпты, guardrails
  src/MpAnalytics.Jobs/           Quartz-расписание синхронизации, дайджеста, отчётов, алертов
  src/MpAnalytics.Contracts/      DTO
  tests/MpAnalytics.UnitTests/
  tests/MpAnalytics.IntegrationTests/
web/                              Angular 22 Mini App
  design-tokens.json              primitive → semantic → component токены
  src/design-tokens.css           сгенерированные CSS-переменные
  scripts/generate-tokens.cjs     генератор (npm run tokens:generate)
  Dockerfile                      многоступенчатая сборка Angular → nginx
  nginx.conf                      статика, CSP/headers, proxy /api, /health,
                                  /openapi, /telegram/webhook
backend/Dockerfile                многоступенчатая сборка .NET API
deploy/                           production-деплой: compose.prod.yaml, Caddyfile,
                                  env/production.env.example, runbook.md
scripts/                          dev-up/down, seed-demo, backup-db, restore-db,
                                  verify-backup, load-check.py,
                                  check-security-headers.sh, dev-harness
compose.yaml                      локальный стек: PostgreSQL 17 + S3 (Silo) + API + web
.dockerignore                     минимальный контекст сборки образов
.github/workflows/                ci.yml (backend, frontend, security, compose),
                                  codeql.yml
docs/acceptance.md                матрица приёмки v1.0 и результаты проверок
```

## Требования

- .NET SDK 10.0.401 (зафиксирован в `global.json`);
- Node.js 24.15+ (зафиксировано в `.nvmrc`);
- Docker Engine/Desktop с Docker Compose;
- `bash` и `python3` (для операционных скриптов и load-check);
- локальный `dotnet-ef` восстанавливается командой `dotnet tool restore`.

## Быстрый старт

### Полный стек в Docker Compose

```bash
cp .env.example .env   # необязательно: в compose есть локальные значения по умолчанию
./scripts/dev-up.sh    # сборка образов и запуск PostgreSQL, S3, API и web
./scripts/seed-demo.sh # опционально: 30 дней mock-данных WB/Ozon
```

После старта доступны:

- веб-приложение (nginx): `http://localhost:4200` — раздаёт development-сборку
  Angular (полный интерфейс открывается вне Telegram через dev-вход) с
  CSP/security headers и проксирует `/api/`, `/health`, `/openapi/`,
  `/telegram/webhook` в API;
- API: `http://localhost:5080` (`/health`, `/openapi/v1.json`);
- PostgreSQL: `localhost:5432` (БД `mp_analytics`, `postgres` / `postgres`);
- S3 API: `http://localhost:9000`, консоль — `http://localhost:9001`.

По умолчанию стек работает в `Development` (dev-auth, миграции и сид при
старте, mock WB/Ozon/ИИ, dev-заглушки секретов). Все параметры задаются через
переменные из `.env.example`; для Production нужно указать
`ASPNETCORE_ENVIRONMENT=Production`, реальные секреты и `Live`-режимы.
Сборка многоступенчатая и кэшируемая: NuGet/npm-зависимости восстанавливаются
до копирования исходников, используются BuildKit cache-mount, минимальные
runtime-образы (Alpine .NET/nginx) и `.dockerignore`. Логи:
`docker compose logs -f api web`; остановка — `./scripts/dev-down.sh`
(`--volumes` удаляет данные). Только инфраструктура:
`docker compose up -d --wait postgres s3`.

### Production-деплой (один сервер)

Production-конфигурация лежит в `deploy/`: `compose.prod.yaml` (PostgreSQL,
one-shot `migrate`, API и web без публикации портов, Caddy 80/443, внешний
S3), `Caddyfile` (автоматический TLS и HSTS), `env/production.env.example`
(только заглушки `CHANGE_ME*`) и пошаговый [deploy/runbook.md](deploy/runbook.md)
(подготовка VM/DNS/S3, Telegram webhook/menu button, `--bind-user`/
`--allow-user`, обновление/откат, cron бэкапов и восстановление). Проверка конфигурации без
секретов:

```bash
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env.example config --quiet
```

`Production` отклоняет dev-заглушки секретов при старте, не регистрирует
`/api/v1/auth/dev` и `/openapi/`. Реальный публичный деплой в CI не
выполняется; см. чек-лист и ограничения в [docs/acceptance.md](docs/acceptance.md).

### Ручной запуск для разработки

Можно запускать API и frontend на хосте, подняв из compose только
инфраструктуру:

```bash
docker compose up -d --wait postgres s3
dotnet tool restore
dotnet run --project backend/src/MpAnalytics.Api
```

Ниже описаны те же адреса API и ручной запуск frontend (`cd web && npm ci &&
npm start`). Данные лежат в named volumes.

В Development API слушает `http://localhost:5080`, при старте применяет
миграции, создаёт dev-запись allowlist (`dev`) и при
`Dev:SeedMockWbAccount=true` / `Dev:SeedMockOzonAccount=true` (по умолчанию в
Development) — WB- и Ozon-аккаунты с mock-кредами, если креды ещё не заданы.
Доступные адреса:

- `GET http://localhost:5080/health` — health-check API и PostgreSQL;
- `GET http://localhost:5080/openapi/v1.json` — OpenAPI;
- `POST http://localhost:5080/api/v1/auth/dev` — dev-токен (только
  Development);
- `GET http://localhost:5080/api/v1/me` — текущий пользователь по
  `Authorization: Bearer <token>`;
- `GET http://localhost:5080/api/v1/audit?limit=50` — журнал аудита действий
  (Bearer, лимит 1..200; записи без секретов и ПДн);
- `GET/PUT/DELETE http://localhost:5080/api/v1/settings/wb/token` — статус,
  установка/замена (`{ "token": "..." }`) и удаление токена WB (Bearer);
- `GET/PUT/DELETE http://localhost:5080/api/v1/settings/ozon/credentials` —
  статус (`configured`, `isActive`, `hasPerformanceKey`, `updatedAt`),
  установка/замена (`{ "clientId": "...", "apiKey": "...",
  "performanceApiKey": "..." }`, последний необязателен) и удаление кредов
  Ozon (Bearer; ключи не возвращаются);
- `POST http://localhost:5080/api/v1/sync` (`{ "type": "full" }` или
  `"orders_stocks"`, `"marketplace": "wb"` (по умолчанию) или `"ozon"`) —
  ручная синхронизация (Bearer, 202);
- `GET http://localhost:5080/api/v1/sync/status?marketplace=ozon` — активный/
  последний запуск, счётчики, свежесть данных выбранного маркетплейса (по
  умолчанию `wb`, Bearer);
- `/api/v1/catalog` (Bearer): `GET /links?status=suggested|confirmed|unlinked`,
  `GET /links/{id}`, `GET /links/{id}/history`, `POST /links`
  (`{ "wbProductId": "...", "ozonProductId": "..." }`), `POST /links/{id}/confirm`,
  `DELETE /links/{id}`, `POST /auto-match`, `GET /unmatched` — единый каталог
  WB+Ozon, привязки и автосопоставление;
- `/api/v1/costs` (Bearer): `PUT /{sku}` (`{ "cost": 500, "packagingCost": 40,
  "otherCosts": 10, "effectiveFrom": "2026-01-01", "note": "..." }`),
  `GET /?effectiveOn=yyyy-MM-dd`, `GET /{sku}` — история себестоимости по SKU;
  импорт и журнал: `POST /api/v1/costs/import` (`{ "fileName":
  "costs.csv", "contentBase64": "..." }`, XLSX/CSV/1С, частичный импорт,
  200 с итогом и ошибками, 400 `ProblemDetails` для формата/пустого файла),
  `GET /api/v1/costs/imports?limit=` (журнал), `GET
  /api/v1/costs/import/template` (XLSX-шаблон);
- `GET http://localhost:5080/api/v1/dashboard/summary?from=yyyy-MM-dd&to=yyyy-MM-dd&marketplace=wb|ozon`
  — P&L-сводка за период МСК (по умолчанию последние 30 дней, максимум 366):
  текущий и предыдущий периоды, разбивка по маркетплейсам, дням, SKU и
  категориям, список недоступных метрик (Bearer);
- `POST http://localhost:5080/api/v1/ai/ask` (Bearer) — вопрос ИИ-ассистенту:
  `{ "question": "Почему упала выручка?", "context": "summary",
  "from": "2026-12-01", "to": "2026-12-07", "marketplace": "wb" }`
  (обязателен только `question`; по умолчанию — последние 7 дней МСК и все
  маркетплейсы). Ответ: `answer`, `table` (готовая таблица backend'а),
  `tools[]`, `usage{promptTokens, completionTokens, totalTokens,
  questionsToday, dailyLimit}`, `cached`, `fallback`, `from`, `to`,
  `marketplace`, `generatedAt`. `400 ProblemDetails` — валидация, `429` —
  дневной лимит вопросов; при сбое провайдера возвращается fallback (`200`)
  без 5xx. Инструменты и guardrails — [docs/ai.md](docs/ai.md);
- `GET /api/v1/dashboard/assortment` — ABC/XYZ, новинки, dead stock и вклад по
  SKU (`from`, `to`, `marketplace`, `category`, `sku`); `GET
  /api/v1/dashboard/stocks` — остатки, days of cover, оборачиваемость, OOS-дни
  и упущенные продажи (`...`, `warehouse`); `GET /api/v1/dashboard/ads` —
  расходы, CTR/CPC/ДРР/ROAS по кампаниям и SKU с прошлым периодом (`...`,
  `campaign`). Шесть дашбордов спринта 7 (все — Bearer, период МСК):
  `GET /api/v1/dashboard/funnel` (воронка и конверсии, `category`, `sku`);
  `GET /api/v1/dashboard/reviews` (отзывы, вопросы, темы, примеры, `category`,
  `sku`); `GET /api/v1/dashboard/search` (запросы, позиции, CTR, `category`,
  `sku`); `GET /api/v1/dashboard/finance` (выручка, удержания, net revenue,
  сверка, contribution margin по SKU, `category`, `sku`); `GET
  /api/v1/dashboard/supplies` (поставки, приёмка, `warehouse`); `GET
  /api/v1/dashboard/prices` (цены и конкуренты Ozon, `category`, `sku`);
- `/api/v1/alerts` (Bearer): `GET /rules`, `POST /rules` (`{ "type":
  "oos|sales_drop|revenue_drop|drr_high|rating_low|returns_growth|fine|
  sync_failure|price_low", "name", "marketplace", "isEnabled", "threshold",
  "windowDays", "cooldownMinutes", "chatId" }`), `PUT /rules/{id}`,
  `DELETE /rules/{id}`, `POST /check` (проверка сейчас, 409 если уже идёт),
  `GET /events?limit=`;
- `GET /api/v1/sync/status?marketplace=wb|ozon` дополнительно отдаёт счётчики
  `funnel`, `reviews`, `questions`, `searchQueries`, `financeOperations`,
  `supplies`, `competitorPrices` и свежесть соответствующих источников;
- `GET http://localhost:5080/api/v1/metrics` — реестр метрик с признаком
  `available`, формулами и примечаниями (Bearer);
- `/api/v1/reports` (Bearer): `POST /` (`{ "type": "summary"|"assortment"|
  "stocks"|"ads"|"funnel"|"reviews"|"search"|"finance"|"supplies"|"prices",
  "marketplace": "wb"|"ozon", "dateFrom": "yyyy-MM-dd", "dateTo": "yyyy-MM-dd",
  "category": "...", "sku": "...", "warehouse": "...", "campaign": "..." }`,
  обязателен только `type`, фильтры применяются к дашбордным типам, ответ 202
  + `Location`), `GET /` (последние 50, `downloadUrl = null`), `GET /{id}`
  (статус, `fileName`, `sizeBytes`, `downloadUrl` — presigned по умолчанию на 1 час только
  для `succeeded` и неистёкших, `deliveredAt`, `error`);
- `POST http://localhost:5080/telegram/webhook` — вебхук Telegram Bot API без
  JWT; заголовок `X-Telegram-Bot-Api-Secret-Token` должен совпадать с
  `Telegram:WebhookSecret` (иначе 401). Команды бота: `/start`, `/help`,
  `/summary [дней]`, `/report [дней]`, `/ask <вопрос>`, `/alerts`, `/sync`,
  `/settings`, `/costs`.

Пример проверки авторизации:

```bash
curl -X POST http://localhost:5080/api/v1/auth/dev
curl -H "Authorization: Bearer <accessToken>" http://localhost:5080/api/v1/me
```

### Демонстрация mock-синхронизации WB и Ozon (30 дней данных)

В Development включён mock-режим (`Integrations:Wb:Mode=Mock`,
`Integrations:Ozon:Mode=Mock`). Запустите полный стек или API (см. выше) и
выполните:

```bash
./scripts/seed-demo.sh
```

Скрипт делает dev-auth, запускает полную синхронизацию WB и Ozon
(`"marketplace": "ozon"`), ждёт завершения обоих запусков и печатает счётчики
каждого (`products`, `prices`, `stocks`, `orders`, `sales`, `ads`, `funnel`,
`reviews`, `questions`, `searchQueries`, `financeOperations`, `supplies`,
`competitorPrices`), сводку каталога (`suggested`, `confirmed`,
несопоставленные товары WB и Ozon), P&L и итоги всех девяти дашбордов
(ассортимент, стоки, реклама, воронка, отзывы, поиск, финансы/сверка,
поставки, цены и конкуренты) за последние 30 дней, затем создаёт XLSX-отчёт
через `POST /api/v1/reports`, дожидаясь его `succeeded` и печатая имя файла,
размер и presigned-ссылку для скачивания. Далее скрипт задаёт демо-вопрос
`POST /api/v1/ai/ask` («Почему упала выручка?») и печатает инструменты,
остаток дневного лимита, ответ и число строк таблицы; импортирует демо-CSV
себестоимости с повтором строки и ошибочной строкой (`POST
/api/v1/costs/import`) и печатает итог, ошибки и журнал; запускает
`POST /api/v1/alerts/check` по правилам Development (OOS, падение выручки,
высокий ДРР) и печатает сводку и события; ставит обновление `/help` в
`POST /telegram/webhook` и сообщает HTTP-статус (доставка ответа требует
привязанного `telegram_user_id` и Telegram Bot API/mock, загрузка файлов через
бота вне объёма). В PostgreSQL появятся WB-данные (12 товаров, 3 склада,
воронка, отзывы/вопросы, поиск, финансовые операции, поставки) и Ozon-данные
(12 товаров, 24 остатка FBO/FBS, отправления и продажи, аналитика, финансы,
поставки и цены конкурентов за 30 дней), рекламная статистика WB (3 кампании)
и Ozon (2 кампании, при наличии `PerformanceApiKey`), mock-история остатков за
прошедшие 29 дней, записи `sync_runs`, `raw_payloads`, 11 предложенных
привязок каталога (10 по артикулу и 1 по баркоду; по одному уникальному
товару с каждой стороны остаются несопоставленными), mock-версии
`cost_history` для 14 SKU (`Dev:SeedMockCosts=true`), поэтому P&L полный
(`unitsWithoutCost = 0`), три демо-правила алертов (`Dev:SeedMockAlerts=true`)
и запись в `cost_imports`. Ручной вариант через curl:

```bash
TOKEN=$(curl -fsS -X POST http://localhost:5080/api/v1/auth/dev | python3 -c 'import json,sys; print(json.load(sys.stdin)["accessToken"])')
curl -fsS -X POST http://localhost:5080/api/v1/sync -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"type":"full"}'
curl -fsS -X POST http://localhost:5080/api/v1/sync -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"type":"full","marketplace":"ozon"}'
curl -fsS "http://localhost:5080/api/v1/sync/status?marketplace=ozon" -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/catalog/links -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/summary -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/assortment -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/stocks -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/ads -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/funnel -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/reviews -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/search -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/finance -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/supplies -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/dashboard/prices -H "Authorization: Bearer $TOKEN"
curl -fsS http://localhost:5080/api/v1/alerts/rules -H "Authorization: Bearer $TOKEN"
curl -fsS -X POST http://localhost:5080/api/v1/alerts/check -H "Authorization: Bearer $TOKEN"
curl -fsS "http://localhost:5080/api/v1/alerts/events?limit=5" -H "Authorization: Bearer $TOKEN"
curl -fsS -o cost-template.xlsx http://localhost:5080/api/v1/costs/import/template -H "Authorization: Bearer $TOKEN"
REPORT_ID=$(curl -fsS -X POST http://localhost:5080/api/v1/reports -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"type":"ads"}' | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])')
curl -fsS "http://localhost:5080/api/v1/reports/${REPORT_ID}" -H "Authorization: Bearer $TOKEN"
```

Проверка бота локально без реального Telegram: в Development
`Telegram:WebhookSecret` уже задан placeholder'ом, а для локального mock Bot
API можно задать `Telegram__ApiBaseUrl` (по умолчанию используется
`https://api.telegram.org`). Пользователю из allowlist нужно привязать
`telegram_user_id` (например, `update allowed_users set telegram_user_id =
12345 where username = 'dev'`) и отправить вебхук:

```bash
curl -fsS -X POST http://localhost:5080/telegram/webhook \
  -H "X-Telegram-Bot-Api-Secret-Token: dev-webhook-secret-not-for-production" \
  -H "Content-Type: application/json" \
  -d '{"update_id":1,"message":{"chat":{"id":12345},"from":{"id":12345},"text":"/summary"}}'
```

Проверить данные можно в PostgreSQL:

```bash
docker compose exec postgres psql -U postgres -d mp_analytics -c \
  "select (select count(*) from products) as products, (select count(*) from orders) as orders, (select count(*) from sales) as sales, (select count(*) from product_links) as links, (select count(*) from raw_payloads) as raw_payloads;"
```

### Frontend (ручной запуск)

```bash
cd web
npm ci
npm start
```

Angular dev server — `http://localhost:4200`, запросы `/api` и `/health`
проксируются на `http://localhost:5080` (`web/proxy.conf.json`). В
development-сборке приложение автоматически входит через
Development-only `POST /api/v1/auth/dev` и открывает полный интерфейс даже
вне Telegram: проверка `initData`/allowlist на фронтенде не выполняется.
Production-сборка (`npm run build`) заменяет environment на
`environment.production.ts` (`devAuth: false`) и сохраняет строгую проверку
`initData` и заглушку «Откройте приложение через Telegram» вне Telegram;
`/api/v1/auth/dev` в Production не регистрируется. Внутри Telegram —
вкладки «Сводка», «Дашборды», «Отчёты», «Настройки» и «ИИ». «Дашборды» открывают хаб с девятью
экранами: «Ассортимент», «Стоки», «Реклама», «Воронка», «Отзывы и вопросы»,
«Поиск», «Финансы», «Поставки», «Цены и конкуренты» (общий компонент фильтров,
графики, таблицы, drill-down, экспорт XLSX, кнопка «Спросить ИИ»); шесть новых
маршрутов — `/dashboards/funnel|reviews|search|finance|supplies|prices`.
`/costs` — себестоимость: ручная форма, история по SKU, импорт XLSX/CSV/1С с
таблицей ошибок, журнал импортов и скачивание шаблона. В «Настройках» —
статус и ручная синхронизация, счётчики/свежесть всех источников, секция
«Алерты» (правила с переключателями, создание/редактирование/удаление,
«Проверить сейчас», журнал событий) и ссылка на `/costs`. «ИИ» (`/ai`) — чат с
контекстом экрана, подсказками и таблицами; кнопка «Спросить ИИ» есть на
«Сводке», всех девяти дашбордах и «Отчётах». «Отчёты» поддерживают все 10
типов с релевантными фильтрами. JWT и `initData` хранятся только в памяти:
после перезагрузки страницы вход выполняется заново.

### Демонстрация Mini App локально (без Telegram)

Запустите полный стек и заполните mock-данные (см. выше):

```bash
./scripts/dev-up.sh
./scripts/seed-demo.sh
```

Контейнер `web` собирается с `ANGULAR_CONFIGURATION=development` и раздаёт
dev-сборку на `http://localhost:4200`; приложение само вызывает
`POST /api/v1/auth/dev`, получает JWT для Development-пользователя `dev` и
открывает полный интерфейс без Telegram. То же работает при ручном запуске
`cd web && npm ci && npm start` (API должен быть на `http://localhost:5080`).

Браузерный harness нужен только для имитации Telegram-темы, `BackButton` и
`start_param`; авторизация через него не требуется:

1. Скопируйте dev-harness в `web/public/`:
   `cp scripts/mini-app-dev-harness.js web/public/dev-telegram-harness.js`.
2. В `web/src/index.development.html` временно добавьте перед `</head>`
   строку `<script src="dev-telegram-harness.js"></script>` (development-сборка
   не подключает внешний `telegram.org`, чтобы локальный запуск не зависел от
   его доступности).
3. Откройте `http://localhost:4200/?tgInitData=dev#/summary` (в dev-режиме
   подпись `initData` не проверяется; параметр нужен только чтобы harness
   включил Telegram-тему/кнопку «Назад»). Дополнительные query-параметры:
   `tgTheme=dark` — тёмная тема, `tgStartParam=summary|dashboards|assortment|stocks|ads|funnel|reviews|search|finance|supplies|prices|reports|costs|ai|settings` —
   deep-link (например, `...&tgTheme=dark&tgStartParam=finance#/summary`).
   Скрипт имитирует `ready`/`expand`, `themeChanged`
   (`window.__setTelegramTheme`), `BackButton` (`window.__telegramBackShown`).
   Для проверки реального `/api/v1/auth/telegram` можно сгенерировать валидный
   `initData` скриптом `scripts/mini-app-dev-initdata.py` и передать его в
   `tgInitData`. После демонстрации удалите
   `web/public/dev-telegram-harness.js` и верните `web/src/index.development.html`
   (`git checkout -- web/src/index.development.html`). В реальном Telegram Mini App
   открывается по HTTPS-адресу из BotFather; регистрация и публичный туннель в
   спринт 4 не входят.

## Конфигурация

Backend читает стандартные .NET-конфиги; секреты задаются переменными
окружения (двойное подчёркивание — разделитель секций):

| Ключ | Значение |
|---|---|
| `ConnectionStrings:Postgres` | Строка подключения к PostgreSQL. В Development задана в `appsettings.Development.json`. |
| `Telegram:BotToken` | Токен бота. В Development — явно фиктивный placeholder; в Production обязателен. |
| `Security:TokenEncryptionKey` | Base64-ключ AES-256-GCM (ровно 32 байта) для шифрования токенов WB/Ozon at rest. В Production обязателен и задаётся только через секреты; в Development — явно помеченный placeholder. |
| `Integrations:Wb:Mode` | `Mock` (Development, фикстуры за 30 дней) или `Live` (HTTP-клиент WB, по умолчанию вне Development). |
| `Integrations:Wb:*` | Базовые URL хостов WB (`ContentBaseUrl`, `PricesBaseUrl`, `StatisticsBaseUrl`, `CommonBaseUrl`, `AdvertBaseUrl` = `https://advert-api.wildberries.ru`), таймаут, `MaxRetries`, `RetryBaseDelay`, размеры страниц `CardsPageSize`/`PricesPageSize`, лимиты запросов в минуту `CardsPerMinute`/`PricesPerMinute`/`StocksPerMinute`/`OrdersPerMinute`/`SalesPerMinute`/`AdsPerMinute`. |
| `Integrations:Ozon:Mode` | `Mock` (Development, фикстуры за 30 дней) или `Live` (HTTP-клиент Seller API, по умолчанию вне Development). |
| `Integrations:Ozon:*` | `BaseUrl` (`https://api-seller.ozon.ru`), `PerformanceBaseUrl` (`https://performance.ozon.ru`), таймаут, `MaxRetries`, `RetryBaseDelay`, размеры страниц `ProductsPageSize`/`InfoBatchSize`/`PricesPageSize`/`StocksPageSize`/`PostingsPageSize`, лимиты запросов в минуту `ProductsPerMinute`/`ProductInfoPerMinute`/`PricesPerMinute`/`StocksPerMinute`/`PostingsPerMinute`/`AdsPerMinute`. |
| `Metrics:Assortment:*` | Пороги ABC/XYZ: `AbcThresholdA` (80), `AbcThresholdB` (95), `XyzThresholdX` (10), `XyzThresholdY` (25); валидируется `0 < A < B <= 100` и `0 < X < Y`. |
| `Sync:InitialBackfillDays` | Глубина первого backfill заказов/продаж и рекламной статистики, а также mock-истории остатков за прошедшие дни (по умолчанию 30 дней). |
| `Sync:OverlapMinutes` | Перекрытие окна инкрементальной синхронизации (по умолчанию 10 минут). |
| `Sync:RawRetentionDays` | TTL записей `raw_payloads` (по умолчанию 90 дней). |
| `Sync:SnapshotRetentionDays` | Срок хранения снимков `prices_snapshot`/`stocks_snapshot` (по умолчанию 90 дней); старые снимки удаляются пакетно при очистке. |
| `Sync:Scheduling:*` | `Enabled` (отключает всё расписание — все 9 Quartz-задач, включая проверку алертов), `TimeZone` (`Europe/Moscow`, используется и для задач отчётов и алертов), `FullSyncCron` (`0 0 3 * * ?` — ежедневно 03:00 МСК), `OrdersStocksCron` (`0 0/30 9-21 * * ?` — каждые 30 минут 09:00–21:00 МСК), `RawCleanupCron` (`0 30 3 * * ?` — очистка raw и старых снимков). |
| `Alerts:Scheduling:*` | `Enabled` (по умолчанию `true`; задача `alert-check`), `Cron` (`0 */15 * * * ?` — проверка правил каждые 15 минут); cron валидируется при старте, часовой пояс — `Sync:Scheduling:TimeZone`. |
| `RateLimiting:AuthPermitLimit`, `AuthWindowSeconds` | Лимит запросов `POST /api/v1/auth/telegram` с одного IP (по умолчанию 20 за 60 с; в Development — 100000). |
| `RateLimiting:WebhookPermitLimit`, `WebhookWindowSeconds` | Лимит запросов `POST /telegram/webhook` с одного IP (по умолчанию 300 за 60 с; в Development — 100000). |
| `RateLimiting:ApiPermitLimit`, `ApiWindowSeconds` | Глобальный лимит API по JWT-пользователю или IP (по умолчанию 600 за 60 с; в Development — 1000000); `/health` исключён. |
| `RateLimiting:MaxRequestBodyBytes` | Максимальный размер тела запроса (по умолчанию 4 МиБ — с запасом для base64-файла себестоимости 2 МиБ; превышение — `413 ProblemDetails`). |
| `Dev:SeedMockWbAccount` | В Development создавать WB-аккаунт с mock-токеном при старте (в Development — `true`). |
| `Dev:SeedMockOzonAccount` | В Development создавать Ozon-аккаунт с mock-кредами при старте (в Development — `true`). |
| `Telegram:InitDataMaxAge` | Максимальный возраст `initData`. Формат .NET `TimeSpan`; 24 часа = `1.00:00:00`. |
| `Telegram:WebhookSecret` | Секрет заголовка `X-Telegram-Bot-Api-Secret-Token` для `POST /telegram/webhook`. В Production обязателен; в Development — явно фиктивный placeholder `dev-webhook-secret-not-for-production`. |
| `Telegram:ApiBaseUrl` | Необязательный override базового URL Telegram Bot API (для локального mock/WireMock; по умолчанию `https://api.telegram.org`). |
| `Storage:Endpoint`, `Storage:PublicEndpoint`, `Storage:Bucket`, `Storage:AccessKey`, `Storage:SecretKey`, `Storage:Region` | S3-совместимое хранилище отчётов (локально Silo `http://localhost:9000`, бакет `mp-analytics`). `PublicEndpoint` — необязательный внешний адрес для presigned-ссылок, если API ходит в S3 по внутреннему имени контейнера (`http://s3:9000`); пусто — используется `Endpoint`. В Compose задано `S3_PUBLIC_ENDPOINT=http://localhost:9000`. В Production ключи доступа обязательны и задаются через окружение; в Development подставлены dev-значения. |
| `Reports:RetentionDays` | Срок хранения отчётов и lifecycle-правила `reports/` (по умолчанию 30 дней). |
| `Reports:MaxPeriodDays` | Максимальная длина периода отчёта и сводки (1..366, по умолчанию 366). |
| `Reports:DownloadUrlTtlHours` | TTL presigned-ссылки на скачивание отчёта в часах (по умолчанию 1 час; ссылка передаётся в JSON и Telegram, поэтому TTL сокращён с 24 часов). |
| `Reports:BotMaxFileBytes` | Максимальный размер XLSX для отправки файлом в чат; больше — ссылкой (по умолчанию 20 МиБ). |
| `Reports:Scheduling:*` | Cron'ы Quartz-задач отчётов: `DailyDigestCron` (`0 0 9 * * ?` — дайджест ежедневно 09:00), `WeeklyReportCron` (`0 0 9 ? * 2` — недельный отчёт по понедельникам 09:00), `ReportCleanupCron` (`0 45 3 * * ?` — очистка истёкших отчётов 03:45). Часовой пояс — `Sync:Scheduling:TimeZone`. |
| `Dev:SeedMockCosts` | В Development засевать mock-версии `cost_history` для 14 SKU (в Development — `true`). |
| `Dev:SeedMockAlerts` | В Development идемпотентно засевать три демо-правила алертов (OOS, падение выручки, высокий ДРР; в Development — `true`). |
| `Jwt:SigningKey` | Ключ подписи JWT (не менее 32 байт). В Production обязателен и задаётся только через секреты. В Development при отсутствии генерируется эфемерный ключ. |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:Lifetime` | Параметры JWT; по умолчанию `mp-analytics`, `mp-analytics-api`, 1 час. |
| `Dev:AllowlistUsername` | Имя dev-пользователя, создаваемого в Development (по умолчанию `dev`). |
| `Ai:Enabled` | Feature flag ИИ (по умолчанию `true`); `false` — детерминированный fallback без лимита и провайдера. |
| `Ai:Mode` | `Mock` (Development, без ключа и сети) или `Live` (DeepSeek, базовый `appsettings.json`). |
| `Ai:BaseUrl` | OpenAI-совместимый endpoint DeepSeek (по умолчанию `https://api.deepseek.com/v1`); абсолютный HTTP(S)-URL. |
| `Ai:ApiKey` | Ключ DeepSeek; в Production обязателен при `Ai:Enabled=true` и `Ai:Mode=Live`, задаётся только через окружение и не логируется. |
| `Ai:Model` | Модель провайдера (по умолчанию `deepseek-flash`). |
| `Ai:TimeoutSeconds` | Таймаут запроса провайдера (по умолчанию 30 с). |
| `Ai:DailyQuestionLimit` | Дневной лимит вопросов на пользователя МСК (по умолчанию 50, 1..1000); хранится атомарно в `ai_usage`. |
| `Ai:CacheTtlMinutes` | TTL in-memory кэша ответов (по умолчанию 15 минут). |
| `Ai:MaxQuestionLength` | Максимальная длина вопроса (по умолчанию 1000, 1..4000). |
| `Ai:MaxToolIterations` | Максимум итераций tool loop (по умолчанию 4, 1..8). |

Переменные окружения: `ConnectionStrings__Postgres`, `Telegram__BotToken`,
`Jwt__SigningKey`, `Security__TokenEncryptionKey`, `Integrations__Wb__Mode`,
`Integrations__Ozon__Mode`, `Ai__Mode`, `Ai__ApiKey` и другие ключи через `__`. Значения из `.env` используются только Docker Compose
и не подставляются в .NET-конфигурацию.

В Production запуск без `Telegram:BotToken`, `Telegram:WebhookSecret`,
`Jwt:SigningKey`, `Security:TokenEncryptionKey`, `Storage:AccessKey` /
`Storage:SecretKey` или `Ai:ApiKey` (при `Ai:Enabled=true`, `Ai:Mode=Live`)
завершается ошибкой валидации опций; известные development-заглушки
(`not-for-production`, `dev-only`, `change-me`, `CHANGE_ME*`, dev-ключ
шифрования и dev-пароль S3) также отклоняются. Миграции в Development
применяются автоматически; в Production их выполняет one-shot `migrate`
(`--migrate`). При старте API во всех окружениях «зависшие» `sync_runs` со
статусом `running` и `report_jobs` со статусом `queued`/`running` помечаются
`failed` до запуска фоновых воркеров. Логи API — JSON со scope
`CorrelationId`; каждый запрос получает/возвращает `X-Correlation-Id` и
пишет структурированную запись без query string. В Production не
регистрируются `/api/v1/auth/dev` и `/openapi/`; `/api/*` отдаётся с
`Cache-Control: no-store`.

## Миграции

Миграции в Production применяются one-shot сервисом `migrate` из
`deploy/compose.prod.yaml` (CLI API `dotnet MpAnalytics.Api.dll --migrate`);
в Development — автоматически при старте. Первый пользователь allowlist в
Production создаётся командой `--allow-user <username>`; для строгой привязки
без риска занятия username чужим аккаунтом используйте
`--bind-user <username> <telegram_id>` (см. runbook).

```bash
dotnet ef migrations add <Name> \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --output-dir Persistence/Migrations
```

Миграции создаются только через EF Core. Сгенерированные файлы сохраняют
исходную форму (block namespace/BOM) — это исключение настроено в
`.editorconfig` для папки `Migrations`.

## Бэкапы и восстановление

```bash
./scripts/backup-db.sh      # pg_dump -Fc, SHA-256, retention 14 дней
./scripts/verify-backup.sh  # восстановление последнего дампа во временную БД
./scripts/restore-db.sh backups/mp_analytics_<UTC>.dump --yes
```

Скрипты работают через Docker Compose (`COMPOSE_FILE=compose.yaml` по
умолчанию; для prod — `COMPOSE_FILE=deploy/compose.prod.yaml` и
`COMPOSE_ENV_FILE=deploy/env/production.env`), каталог дампов задаётся
`BACKUP_DIR` (по умолчанию `backups/`, исключён из git), срок хранения —
`RETENTION_DAYS`. `restore-db.sh` требует `--yes`, проверяет SHA-256 и
перезаписывает объекты целевой БД; перед восстановлением остановите `api` и
`web`. `verify-backup.sh` проверяет checksum, восстанавливает дамп во
временную БД, сверяет EF-миграции и ключевые таблицы и удаляет временную БД.
На production-сервере ежедневный cron бэкапа, еженедельная проверка и
offsite-копирование описаны в [deploy/runbook.md](deploy/runbook.md).

## Нагрузочная и security-проверка

```bash
./scripts/load-check.py --api-url http://localhost:5080
./scripts/check-security-headers.sh http://localhost:4200
dotnet list backend/MpAnalytics.sln package --vulnerable --include-transitive
cd web && npm audit --omit=dev --audit-level=high
```

`load-check.py` требует запущенный Development-стенд с данными
`./scripts/seed-demo.sh`: проверяет p95 всех десяти дашбордов (≤ 5 с для
`/dashboard/summary`, ≤ 3 с для остальных при concurrency 3), e2e XLSX-отчёт
и AI-ответ (≤ 30 с). Результаты локального прогона и матрица приёмки —
в [docs/acceptance.md](docs/acceptance.md).

## Проверки

```bash
# backend
dotnet restore backend/MpAnalytics.sln
dotnet build backend/MpAnalytics.sln -c Release --no-restore
dotnet test backend/MpAnalytics.sln -c Release --no-build
dotnet format backend/MpAnalytics.sln --verify-no-changes --no-restore
dotnet ef migrations has-pending-model-changes \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --configuration Release --no-build

# frontend
cd web
npm ci
npm run lint
npm run format:check
npm test -- --watch=false
npm run build
```

Интеграционные тесты поднимают PostgreSQL 17 через Testcontainers, поэтому
нужен запущенный Docker. CI (`.github/workflows/ci.yml`) выполняет эти же
проверки, аудит NuGet/npm (`security`), валидирует dev- и prod-compose и
Caddyfile, собирает образы, поднимает полный стек, проверяет CSP/security
headers, `seed-demo.sh`, `load-check.py` и `backup-db.sh` +
`verify-backup.sh`; `.github/workflows/codeql.yml` запускает CodeQL для C# и
TypeScript. Локальная проверка образов и приёмки:

```bash
docker compose config --quiet
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env.example config --quiet
docker compose build
./scripts/dev-up.sh
./scripts/seed-demo.sh
./scripts/check-security-headers.sh http://localhost:4200
./scripts/load-check.py --api-url http://localhost:5080
./scripts/backup-db.sh
./scripts/verify-backup.sh
./scripts/dev-down.sh --volumes
```

## Ограничения v1.0 (приёмка)

Полная матрица FR/NFR, фактические результаты проверок, известные ограничения
и чек-лист ручной передачи — в [docs/acceptance.md](docs/acceptance.md).

- Аудит действий (`audit_log`, `GET /api/v1/audit`) пишется в ту же БД и не
  имеет UI/retention; allowlist в v1 управляется CLI-командами `--allow-user`
  и `--bind-user` (UI/API управления allowlist нет). Отдельного канала алертов разработчику
  нет: сбои синхронизации покрываются правилом `sync_failure` с доставкой в
  Telegram/журналом, плюс warning/error-логи и health-check.
- Production-артефакты (`deploy/compose.prod.yaml`, `Caddyfile`, runbook)
  проверяются валидацией конфигурации и тестами, но публичный TLS-деплой на
  реальном сервере/домене и реальный Telegram iOS/Android/Desktop в этом
  окружении не выполнялись. CSP для Telegram-скрипта и iframe настроена, но
  требует проверки в реальном клиенте; `style-src` допускает `'unsafe-inline'`
  из-за Angular Material, скрипты ограничены `'self'` и `https://telegram.org`.
- Бэкапы по умолчанию лежат на хосте (retention 14 дней, SHA-256, проверенное
  восстановление); offsite-копирование и cron на сервере настраивает
  оператор по runbook. Внешний S3 и lifecycle `reports/` в Production
  создаются заранее оператором.
- Нагрузочные цифры NFR-2 получены на локальном Docker/Development с
  mock-данными и mock-ИИ; на production-железе и с live-провайдерами нужен
  отдельный замер.
- Ниже — ограничения функциональности, унаследованные с sprint 7 (сводка
  P&L, live-контракты WB/Ozon/DeepSeek, Mini App, отчёты, бот, S3).

- Сводка P&L намеренно остаётся валовой (`gmv_bought − cogs`): комиссия,
  логистика, хранение, эквайринг, штрафы, удержания, сверка и contribution
  margin доступны в дашборде «Финансы» (`/dashboards/finance`). В реестре
  `GET /api/v1/metrics` финансовые метрики помечены доступными со ссылкой на
  дашборд; `notAvailable` в сводке пуст. Сверка сопоставляет выкупленный GMV и
  сумму финансовых операций продаж с допуском
  `max(1 ₽; 1% финансовой выручки)` и статусами `matched`/`mismatch`/
  `unavailable`.
- Цены конкурентов синхронизируются только для Ozon; для WB данные
  конкурентов недоступны — API честно возвращает `competitorDataAvailable =
  false`, UI показывает пояснение и только собственные цены.
- Финансовые и аналитические live-контракты WB/Ozon (воронка, отзывы,
  вопросы, поиск, финансы, поставки, цены конкурентов) зафиксированы unit/
  WireMock-тестами и не проверялись реальными ключами; mock-режим не требует
  ключей. Опциональные источники при 401/403/404 пропускаются с warning-логом
  и не прерывают полную синхронизацию; инкрементальная `orders_stocks`
  обновляет только заказы/остатки/продажи. История остатков и новые источники
  в live-режиме накапливаются синхронизациями.
- Алерты проверяются Quartz-задачей `alert-check` (по умолчанию каждые 15
  минут); `Sync:Scheduling:Enabled=false` отключает всё расписание, включая
  алерты, а `Alerts:Scheduling:Enabled` — только задачу алертов. При
  отсутствии получателей или сбое Telegram событие сохраняется с
  `deliveryError`, доставка не повторяется автоматически; кулдаун
  применяется к правилу после срабатывания. Telegram ID/chat ID в логи не
  пишутся.
- Импорт себестоимости принимает XLSX/CSV/1С до 2 МиБ и 5000 строк (тело
  запроса API — до 4 МиБ из-за base64); ошибки строк не отменяют импорт
  валидных строк, в журнале хранится до 200 ошибок JSONB. Загрузка файлов
  через Telegram-бота вне объёма — webhook принимает только текст; команда
  `/costs` даёт сводку и подсказку открыть Mini App `/costs`.
- ИИ-слой: live-контракт DeepSeek (`/chat/completions`, tool calling, usage)
  проверен WireMock-тестами и не проверялся реальным ключом; в
  Development/CI используется детерминированный `MockChatClient`, eval из 28
  вопросов проверяет выбор инструмента и точность чисел относительно
  детерминированного слоя (семантику live-модели нужно оценить отдельно).
  Кэш ответов in-memory на инстанс API; дневной лимит и токены атомарны в
  PostgreSQL. `get_funnel` и `get_reviews_summary` используют
  синхронизированные `funnel_daily`/`reviews` и возвращают `available=false`
  при отсутствии данных; `MockReviewInsightsRepository` остаётся fallback'ом
  для тестов/хостов без Infrastructure. Streaming и параллельный вызов
  инструментов не реализованы.
- Mini App содержит «Сводку», хаб «Дашборды» с девятью экранами (ассортимент,
  стоки, реклама, воронка, отзывы, поиск, финансы, поставки, цены), «Отчёты»
  (10 типов), «Настройки» (аккаунты, синхронизация, счётчики/свежесть,
  алерты), `/costs` и «ИИ». UI allowlist, редактирования расписаний, лимитов
  ИИ и шаблонов сообщений — после появления API; в «Настройках» это отмечено
  пояснением, без фиктивных контролов.
- Сессия Mini App хранится только в памяти: в production перезагрузка
  страницы повторно авторизует по `initData` (пока он валиден, 24 часа), в
  development-сборке — через `/api/v1/auth/dev`. Реальный
  Telegram-клиент/устройство не проверялся — локальная демонстрация может
  использовать браузерный harness, а контракт
  `window.Telegram.WebApp` покрыт unit-тестами. Production-конфигурация
  (`deploy/compose.prod.yaml`, Caddy TLS, CSP) добавлена в ADR 0013 и
  проверена валидацией; публичный деплой требует ручной проверки по
  `deploy/runbook.md`. Локальный `compose.yaml` по умолчанию использует
  Development и dev-заглушки секретов — для Production их нужно заменить.
- Отчёты поддерживают типы `summary`, `assortment`, `stocks`, `ads`,
  `funnel`, `reviews`, `search`, `finance`, `supplies`, `prices`
  (WB/Ozon/оба) и фильтры дашбордов; фоновая очередь отчётов, Quartz job
  store и канал обновлений бота — in-memory, рассчитаны на один инстанс API;
  «зависшие» после рестарта отчёты помечаются `failed` без автоперезапуска.
  Presigned-ссылки по умолчанию живут 1 час (`Reports:DownloadUrlTtlHours`), retention — 30 дней; при необходимости TTL можно увеличить конфигурацией.
- Live-контракты рекламы WB Adv (`promotion/count`, `fullstats`), Ozon
  Performance (`client/campaign`, `client/statistics`) и новых источников
  зафиксированы WireMock-тестами и не проверялись с реальными токенами; без
  `PerformanceApiKey` рекламный этап Ozon пропускается. История остатков в
  live-режиме накапливается синхронизациями и ограничена retention снимков
  (90 дней), поэтому OOS/оборачиваемость считаются только по наблюдаемым
  дням.
- JWT проверяется на активность записи `allowed_users` при каждом запросе
  (`OnTokenValidated`), поэтому деактивация пользователя отзывает доступ сразу,
  не дожидаясь истечения часа. Первичную привязку по username можно исключить,
  заранее указав Telegram ID командой `--bind-user`; вебхук Telegram
  дедуплицирует `update_id` в пределах 10 минут.
- Бот доступен только пользователям `allowed_users` с активной записью и
  привязанным `telegram_user_id`; команды — `/start`, `/help`,
  `/summary [дней]`, `/report [дней]` (1..90 дней, по умолчанию 7/30),
  `/ask <вопрос>` и любой свободный текст (→ ИИ-ассистент, период 7 дней МСК),
  `/alerts`, `/sync`, `/settings`, `/costs`. Файл отчёта больше 20 МиБ
  отправляется presigned-ссылкой. Регистрация вебхука
  (`setWebhook`/`deleteWebhook`) и публичный туннель выполняются вручную/при
  деплое; реальный Bot API не проверялся — контракт зафиксирован WireMock;
  входящие файлы бот не принимает.
- S3: один бакет, без IAM-ролей, мультибакетности и CDN; lifecycle-правило
  `reports/` и задача `report-cleanup` удаляют объекты через 30 дней.
- Реальные ключи WB и Ozon не проверялись: форматы запросов/ответов и
  retry-поведение зафиксированы тестами на WireMock; mock-режим не требует
  ключей.

## Документация

- [docs/PLAN.md](docs/PLAN.md) — требования, архитектура, план;
- [docs/tasks/sprint-0.md](docs/tasks/sprint-0.md) — план спринта 0;
- [docs/tasks/sprint-1.md](docs/tasks/sprint-1.md) — план спринта 1;
- [docs/tasks/sprint-2.md](docs/tasks/sprint-2.md) — план спринта 2;
- [docs/tasks/sprint-3.md](docs/tasks/sprint-3.md) — план спринта 3;
- [docs/tasks/sprint-4.md](docs/tasks/sprint-4.md) — план спринта 4;
- [docs/tasks/sprint-5.md](docs/tasks/sprint-5.md) — план спринта 5;
- [docs/tasks/sprint-6.md](docs/tasks/sprint-6.md) — план спринта 6;
- [docs/tasks/sprint-7.md](docs/tasks/sprint-7.md) — план спринта 7;
- [docs/tasks/sprint-8.md](docs/tasks/sprint-8.md) — план спринта 8 (v1.0);
- [docs/acceptance.md](docs/acceptance.md) — матрица приёмки v1.0 и результаты проверок;
- [deploy/runbook.md](deploy/runbook.md) — production-деплой, бэкапы и эксплуатация;
- [docs/metrics.md](docs/metrics.md) — реестр метрик, правила дашбордов, COGS и алертов;
- [docs/ai.md](docs/ai.md) — ИИ-слой: инструменты, guardrails, конфиг и eval;
- [docs/design-system.md](docs/design-system.md) — дизайн-система: токены, компоненты, темы, доступность;
- [docs/adr/](docs/adr/) — принятые архитектурные решения (0001–0018);
- [AGENTS.md](AGENTS.md) — правила работы для AI-агентов;
- [CHANGELOG.md](CHANGELOG.md) — история изменений.
