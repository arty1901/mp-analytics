# MP Analytics

Telegram-бот и Telegram Mini App для аналитики продавца на Wildberries и Ozon:
дашборды, отчёты XLSX, алерты и ИИ-аналитика.

Спецификация — [docs/PLAN.md](docs/PLAN.md). Значимые решения —
[docs/adr/](docs/adr/), планы задач — [docs/tasks/](docs/tasks/).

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

## Стек

| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql, JWT Bearer, Quartz.NET, AES-256-GCM, ClosedXML, AWSSDK.S3, Telegram.Bot |
| БД | PostgreSQL 17 |
| Файлы | S3-совместимое хранилище; локально Silo (см. ADR 0002) |
| Frontend | Angular 22, Angular Material, Chart.js, Vitest, ESLint, Prettier, hash-роутинг |
| Тесты | xUnit, Testcontainers, WireMock.Net; Playwright — в следующих спринтах |
| Инфраструктура | Docker Compose, GitHub Actions, Dependabot |

## Структура

```
docs/
  PLAN.md               спецификация (источник правды)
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
  Dockerfile                      многоступенчатая сборка Angular → nginx
  nginx.conf                      раздача статики, proxy /api, /health, /openapi
backend/Dockerfile                многоступенчатая сборка .NET API
scripts/                          dev-up.sh, dev-down.sh, seed-demo.sh,
                                  mini-app-dev-initdata.py, mini-app-dev-harness.js
compose.yaml                      PostgreSQL 17 + S3 (Silo) + API + web
.dockerignore                     минимальный контекст сборки образов
.github/workflows/ci.yml          backend, frontend, compose
```

## Требования

- .NET SDK 10.0.401 (зафиксирован в `global.json`);
- Node.js 24.15+ (зафиксировано в `.nvmrc`);
- Docker Engine/Desktop с Docker Compose;
- локальный `dotnet-ef` восстанавливается командой `dotnet tool restore`.

## Быстрый старт

### Полный стек в Docker Compose

```bash
cp .env.example .env   # необязательно: в compose есть локальные значения по умолчанию
./scripts/dev-up.sh    # сборка образов и запуск PostgreSQL, S3, API и web
./scripts/seed-demo.sh # опционально: 30 дней mock-данных WB/Ozon
```

После старта доступны:

- веб-приложение (nginx): `http://localhost:4200` — раздаёт Angular-сборку и
  проксирует `/api/`, `/health`, `/openapi/` в API;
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
  (статус, `fileName`, `sizeBytes`, `downloadUrl` — presigned на 24 часа только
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
проксируются на `http://localhost:5080` (`web/proxy.conf.json`). Вне
Telegram приложение показывает заглушку «Откройте приложение через
Telegram»; внутри Telegram — вкладки «Сводка», «Дашборды», «Отчёты»,
«Настройки» и «ИИ» с входом по `initData`. «Дашборды» открывают хаб с девятью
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

Контейнер `web` раздаёт production-сборку на `http://localhost:4200`; для
локального браузерного harness с `window.Telegram.WebApp` остановите его и
запустите Angular dev server с тем же proxy на API:

```bash
docker compose stop web
cd web && npm ci && npm start
```

Затем временно подмените `window.Telegram.WebApp`, чтобы приложение
поверило, что открыто в Telegram:

1. Скопируйте dev-harness в `web/public/`:
   `cp scripts/mini-app-dev-harness.js web/public/dev-telegram-harness.js`.
2. В `web/src/index.html` временно замените подключение
   `https://telegram.org/js/telegram-web-app.js` на
   `<script src="dev-telegram-harness.js"></script>`.
3. Сгенерируйте валидный `initData` для Development-бота (пользователь `dev`)
   и URL-кодируйте его для query-параметра:

```bash
INIT_DATA=$(python3 scripts/mini-app-dev-initdata.py)
ENCODED=$(python3 -c 'import sys, urllib.parse; print(urllib.parse.quote(sys.argv[1], safe=""))' "$INIT_DATA")
echo "http://localhost:4200/?tgInitData=${ENCODED}#/summary"
```

Откройте напечатанный URL. Дополнительные query-параметры harness:
`tgTheme=dark` — тёмная тема, `tgStartParam=summary|dashboards|assortment|stocks|ads|funnel|reviews|search|finance|supplies|prices|reports|costs|ai|settings` —
deep-link (например, `...&tgTheme=dark&tgStartParam=finance#/summary`). Скрипт
имитирует `ready`/`expand`, `themeChanged` (`window.__setTelegramTheme`),
`BackButton` (`window.__telegramBackShown`). Это только локальный dev-стенд:
`initData` в URL не используется в production. После демонстрации удалите
`web/public/dev-telegram-harness.js` и верните `web/src/index.html`
(`git checkout -- web/src/index.html`). В реальном Telegram Mini App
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
| `Reports:DownloadUrlTtlHours` | TTL presigned-ссылки на скачивание отчёта (по умолчанию 24 часа). |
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
`Jwt:SigningKey`, `Security:TokenEncryptionKey` или `Storage:AccessKey` /
`Storage:SecretKey` завершается ошибкой валидации опций. Миграции в
Development применяются автоматически; в Production их нужно запускать явно.
При старте API во всех окружениях «зависшие» `sync_runs` со статусом
`running` и `report_jobs` со статусом `queued`/`running` помечаются `failed`
до запуска фоновых воркеров.

## Миграции

```bash
dotnet ef migrations add <Name> \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --output-dir Persistence/Migrations
```

Миграции создаются только через EF Core. Сгенерированные файлы сохраняют
исходную форму (block namespace/BOM) — это исключение настроено в
`.editorconfig` для папки `Migrations`.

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
проверки, валидирует `compose.yaml`, собирает образы `api`/`web`, поднимает
полный стек и проверяет `/health` и `web`. Локальная проверка образов:

```bash
docker compose config --quiet
docker compose build
./scripts/dev-up.sh
./scripts/seed-demo.sh
./scripts/dev-down.sh --volumes
```

## Ограничения спринта 7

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
- Сессия Mini App хранится только в памяти: перезагрузка страницы повторно
  авторизует по `initData` (пока он валиден, 24 часа). Реальный
  Telegram-клиент/устройство и публичный HTTPS-туннель не проверялись —
  локальная демонстрация использует браузерный harness и dev `initData`, а
  контракт `window.Telegram.WebApp` покрыт unit-тестами. Полный стек
  собирается и запускается через Docker Compose (ADR 0012), `web` раздаётся
  nginx с proxy `/api`, `/health`, `/openapi`; публичного TLS/Caddy,
  `compose.prod.yaml` и CSP для Telegram iframe нет. Compose по умолчанию
  использует Development и dev-заглушки секретов — для Production их нужно
  заменить, как указано в `.env.example`.
- Отчёты поддерживают типы `summary`, `assortment`, `stocks`, `ads`,
  `funnel`, `reviews`, `search`, `finance`, `supplies`, `prices`
  (WB/Ozon/оба) и фильтры дашбордов; фоновая очередь отчётов, Quartz job
  store и канал обновлений бота — in-memory, рассчитаны на один инстанс API;
  «зависшие» после рестарта отчёты помечаются `failed` без автоперезапуска.
  Presigned-ссылки живут 24 часа, retention — 30 дней.
- Live-контракты рекламы WB Adv (`promotion/count`, `fullstats`), Ozon
  Performance (`client/campaign`, `client/statistics`) и новых источников
  зафиксированы WireMock-тестами и не проверялись с реальными токенами; без
  `PerformanceApiKey` рекламный этап Ozon пропускается. История остатков в
  live-режиме накапливается синхронизациями и ограничена retention снимков
  (90 дней), поэтому OOS/оборачиваемость считаются только по наблюдаемым
  дням.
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
- [docs/metrics.md](docs/metrics.md) — реестр метрик, правила дашбордов, COGS и алертов;
- [docs/ai.md](docs/ai.md) — ИИ-слой: инструменты, guardrails, конфиг и eval;
- [docs/adr/](docs/adr/) — принятые архитектурные решения (0001–0012);
- [AGENTS.md](AGENTS.md) — правила работы для AI-агентов;
- [CHANGELOG.md](CHANGELOG.md) — история изменений.
