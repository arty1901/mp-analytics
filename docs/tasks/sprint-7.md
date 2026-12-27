# Sprint 7 Implementation Plan — все 10 дашбордов, алерты и юнит-экономика

> **For agentic workers:** REQUIRED SUB-SKILL: Use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** выполнено; ветка `feat/sprint-7-dashboards-alerts`.

**Goal:** закрыть FR-6, FR-7.3, FR-7.7–7.10, FR-8, FR-10 (команды алертов,
синхронизации и настроек), FR-12, FR-14 в объёме спринта 7: шесть новых
дашбордов (воронка, отзывы и вопросы, поисковые запросы, финансы и сверка,
поставки и приёмка, цены и конкуренты Ozon), юнит-экономика по SKU,
импорт себестоимости XLSX/CSV/1С-файл + шаблон и журнал импортов, правила
алертов восьми типов с проверкой по расписанию, антиспам-кулдауном,
доставкой в Telegram и журналом, команды бота `/alerts`, `/sync`,
`/settings`, а также обновление отчётов, AI-инструментов и Mini App.

**Architecture:** доменные модели, расчёты и валидация — в
`MpAnalytics.Core` без EF/HTTP; EF-сущности, конфигурации, репозитории,
XLSX/CSV-ридер и шаблон импорта — в `MpAnalytics.Infrastructure`; коннекторы
WB/Ozon (mock и live), синхронизация и upsert — в `Infrastructure/Sync` и
`Integrations`; HTTP endpoints и маппинг — в тонком `MpAnalytics.Api`;
Quartz-задача проверки алертов — в `MpAnalytics.Jobs`; инструменты и отчёты
AI — в `MpAnalytics.Ai`; UI — в `web` (standalone/signals/OnPush, без NgRx).
Зависимости проектов не меняются.

**Tech Stack:** .NET 10, EF Core 10 + PostgreSQL 17, ClosedXML, Quartz, xUnit,
Testcontainers, WireMock; Angular 22, Angular Material, signals/OnPush,
Vitest, Chart.js.

**Spec:** `docs/PLAN.md` FR-6, FR-7.3, FR-7.7–7.10, FR-8, FR-10, FR-12,
FR-14; ADR 0003, 0005, 0006, 0009, 0010; `docs/metrics.md`.

## Global Constraints

- Все числа считает детерминированный слой Core; LLM только выбирает
  инструменты и формулирует текст. Для новых дашбордов backend возвращает
  готовые метрики, серии, таблицы и подписи.
- Периоды — МСК (`MoscowTime`), даты включительно `yyyy-MM-dd`, по умолчанию
  30 дней, максимум 366; деньги `numeric(18,2)` (2 знака), проценты — 2 знака
  (`MidpointRounding.AwayFromZero`), время UTC `timestamptz`.
- В логи не попадают секреты, JWT, `initData`, Telegram ID, тексты отзывов и
  контакты; тексты отзывов/вопросов очищаются `ReviewTextSanitizer` до
  отдачи в API/AI/лог. API возвращает `ProblemDetails` (RFC 7807).
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача —
  отдельный conventional-коммит с зелёными build/test/format (backend) или
  lint/format/test/build (frontend).
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека. `.env`, токены и временные dev-harness не коммитятся.

## Архитектурные решения и границы

### Новые источники и синхронизация

- Коннекторы WB/Ozon получают методы для:
  - воронки (`funnel_daily`: просмотры → корзина → заказы → выкупы);
  - отзывов и вопросов (`reviews`, `questions`, без ПДн авторов, только
    очищенный текст, оценка, даты создания/ответа);
  - поисковых запросов и позиций (`search_query_daily`: запрос, товар,
    позиция, показы, клики, заказы, выручка);
  - финансовых операций (`finance_operations`: продажи, комиссии,
    логистика, хранение, эквайринг, штрафы/удержания, выплаты, прочее;
    хранится положительная величина, знак определяется типом);
  - поставок и приёмки (`supplies`: план/факт/брак, статусы, даты);
  - цен конкурентов Ozon (`competitor_prices`: собственные и минимальная/
    средняя цена конкурентов).
- Mock-клиенты генерируют детерминированные данные для 12 товаров на
  горизонте последних 30 дней; live-клиенты вызывают соответствующие
  эндпоинты, парсеры терпимы к отсутствию необязательных полей, ответы
  сохраняются в `raw_payloads`. Опциональные источники (например, Premium
  Ozon, отзывы WB) при 401/403/404 пропускаются с warning-логом и не валят
  полную синхронизацию.
- Полная синхронизация выполняет новые стадии после товаров/цен/рекламы;
  инкрементальная `orders_stocks` — только заказы/остатки/продажи как
  раньше. `SyncCounts`, `SyncRun` и `sync_runs` получают счётчики новых
  источников; `SyncStatusService`/API — их свежесть.
- Синхронизация идемпотентна: upsert по естественным ключам, `ProductId`
  подставляется по товару аккаунта, при отсутствии товара сохраняются
  внешний ID/артикул/название.

### Дашборды (FR-7.7–7.10, FR-8)

Все дашборды поддерживают период/МП и релевантные фильтры (категория, SKU,
склад), сравнение с предыдущим периодом где применимо, серию по дням, срез
по SKU/категориям/складам, пустое состояние, экспорт XLSX и кнопку «Спросить
ИИ» с контекстом. API: `GET /api/v1/dashboard/{funnel,reviews,search,finance,
supplies,prices}`.

1. **Воронка** (`funnel_daily`): просмотры, корзина, заказы, выкупы;
   конверсии просмотр→корзина, корзина→заказ, заказ→выкуп, сквозная;
   текущий/прошлый период; серия; таблица по SKU; фильтры период, МП,
   категория, SKU.
2. **Отзывы и вопросы** (`reviews`, `questions`): количество отзывов,
   средний рейтинг и динамика, доля позитивных (4–5★)/негативных (1–2★),
   распределение 1–5★, скорость ответа (доля и среднее время ответа),
   темы/топ-проблемы (детерминированные ключевые слова по очищенному
   тексту), последние очищенные примеры, количество вопросов и доля
   отвеченных; серия по дням; таблица по SKU; период/МП/категория/SKU.
3. **Поиск** (`search_query_daily`): уникальные запросы, показы, клики, CTR,
   заказы, доля заказов из поиска, конверсия клик→заказ, средняя позиция;
   топ-запросы и таблица по SKU; серия; период/МП/категория/SKU.
4. **Финансы и юнит-экономика** (`finance_operations` + продажи/заказы/
   реклама/себестоимость): выручка по финансовым операциям, комиссия,
   логистика, хранение, эквайринг, штрафы/удержания, прочие удержания,
   выплаты, `net_revenue = revenue − комиссия − логистика − хранение −
   эквайринг − штрафы − удержания − прочее`; сверка заказы↔выкупы↔продажи↔
   финансовые продажи (расхождения сумм и количества, статус «сверено/есть
   расхождения»); юнит-экономика по SKU: выручка, удержания МП, net revenue,
   COGS, реклама, contribution margin (`net_revenue − COGS − реклама`) и
   маржа %; серия по дням; таблица операций; период/МП/категория/SKU.
   Summary P&L остаётся валовой прибылью (`GMV − COGS`), финансовая
   юнит-экономика доступна в этом дашборде; в `MetricRegistry` финансовые
   метрики помечаются доступными со ссылкой на дашборд, `notAvailable` в
   сводке становится пустым, UI сводки даёт ссылку на «Финансы».
5. **Поставки и приёмка** (`supplies`): количество поставок, план/принято/
   брак, расхождение (план − принято), доля приёмки, приёмка в срок, среднее
   время приёмки, разбивка по статусам и складам, список поставок; серия по
   датам; период/МП/склад.
6. **Цены и конкуренты** (`competitor_prices`, Ozon): товары с ценами,
   средняя собственная цена и скидка, средний/минимальный индекс цен
   (собственная/конкурентная), количество SKU дешевле/на уровне/дороже
   средней цены конкурентов, таблица по SKU со статусом; серия средней
   собственной и конкурентной цены; период/МП/категория/SKU; для WB данные
   конкурентов недоступны — показывается пояснение и пустое состояние, а не
   выдуманные значения.

### Алерты (FR-12)

- Типы правил: `oos` (OOS-дни ≥ порог), `sales_drop` (падение выкупленных
  единиц ≥ порог % к прошлому периоду), `revenue_drop` (падение GMV выкупа
  ≥ порог %), `drr_high` (ДРР ≥ порог %), `rating_low` (средний рейтинг ≤
  порог), `returns_growth` (рост возвратов ≥ порог % к прошлому периоду),
  `fine` (сумма штрафов/удержаний ≥ порог ₽), `sync_failure` (есть
  неуспешные синхронизации за окно), `price_low` (итоговая цена SKU ниже
  порога ₽).
- Сущности: `AlertRule` (`type`, `name`, `marketplace?`, `is_enabled`,
  `threshold`, `window_days`, `cooldown_minutes`, `chat_id?`,
  `last_triggered_at`, метки времени) и `AlertEvent` (`rule_id?`, `type`,
  `severity`, `marketplace?`, `title`, `message`, `trigger_value`,
  `threshold_value`, `entity_key`, `triggered_at`, `delivered_at`,
  `delivery_error?`).
- `AlertService` в Core: CRUD с валидацией (тип, порог по типу, окно 1..90
  дней, кулдаун 0..43200 минут, chat_id > 0), `CheckAsync`:
  - отключённые правила и правила в кулдауне пропускаются;
  - расчёт через существующие сервисы метрик (`StocksMetricsService`,
    `SummaryMetricsService`, `AdsMetricsService`, `ReviewInsightsService`/
    `ReviewsMetricsService`, `FinanceMetricsService`, `PricesMetricsService`,
    `ISyncRunRepository.CountFailedSinceAsync`);
  - при срабатывании создаётся `AlertEvent`, обновляется
    `LastTriggeredAt`; получатели — `chat_id` правила либо активные
    allowlist-пользователи с Telegram ID; отправка через
    `ITelegramMessenger`, ошибки доставки сохраняются в `DeliveryError` и не
    роняют проверку остальных правил;
  - сообщения — plain text с ключевыми числами/периодом, без секретов и ПДн.
- API: `GET/POST /api/v1/alerts/rules`, `PUT/DELETE /api/v1/alerts/rules/{id}`,
  `POST /api/v1/alerts/check`, `GET /api/v1/alerts/events?limit=`;
  `ProblemDetails` 400/404/409. Quartz-задача `AlertCheckJob` с секцией
  `Alerts:Scheduling` (`Enabled`, `Cron`/интервал, валидация) и Dev-сид
  демо-правил (OOS, падение выручки, ДРР).
- Бот: `/alerts` — последние срабатывания и активные правила (кратко),
  `/sync` — последние синхронизации и свежесть, `/settings` — статус
  аккаунтов/интеграций, подсказка по управлению в Mini App; `/help`
  обновляется.
- Mini App Settings: секция «Алерты» — список правил с переключателем,
  создание/редактирование/удаление, «Проверить сейчас», журнал последних
  событий; понятные типы и подсказки, light/dark, доступность.

### Импорт себестоимости (FR-6)

- Core: `CostImport` (журнал: файл, формат, автор, всего/добавлено/
  обновлено/ошибок, сериализованные ошибки, время), `ICostImportRepository`,
  `ICostImportFileReader` (Infrastructure: чтение XLSX ClosedXML и CSV/1С с
  `;`/`,`/таб, кавычки, BOM, кодировка UTF-8/Windows-1251, шаблон XLSX),
  `CostImportService` с валидацией строк (SKU, суммы ≥0 и ≤2 знаков,
  дата `yyyy-MM-dd`/`dd.MM.yyyy`, заметка) и частичным импортом: валидные
  строки сохраняются, ошибочные попадают в отчёт с номером строки и
  причиной; идемпотентный upsert по `(SKU, EffectiveFrom)`, последняя строка
  файла побеждает; размер файла ≤ 2 МБ, ≤ 5000 строк.
- API: `POST /api/v1/costs/import` (`{ fileName, contentBase64 }`),
  `GET /api/v1/costs/imports?limit=`, `GET /api/v1/costs/import/template`
  (XLSX-шаблон с инструкцией и примером). `PUT /api/v1/costs/{sku}` остаётся
  для ручного ввода. Ошибки формата/пустого файла — 400 ProblemDetails;
  частичные ошибки — 200 с итогом и журналом.
- Mini App `/costs`: текущие себестоимости, ручная форма (создание/правка
  даты), история по SKU, загрузка файла, скачивание шаблона, итог импорта
  с таблицей ошибок, журнал импортов; ссылка из Settings и Summary. Бот:
  команда `/costs` со сводкой и подсказкой загрузить файл в Mini App (загрузка
  файлов в боте вне объёма — webhook принимает только текст; зафиксировано в
  ADR 0011 и README).

### Отчёты, AI и бот

- `ReportJob`/`ReportService`/`ReportProcessor`/`XlsxReportExporter` и
  frontend `ReportType` расширяются типами `funnel`, `reviews`, `search`,
  `finance`, `supplies`, `prices`; документ и XLSX содержат KPI, серию и
  таблицы соответствующего дашборда. Фильтры: category/sku где применимо,
  warehouse для supplies; `GenerateReport` AI whitelist и mock-роутинг
  обновляются, метки типов — в `AiToolSession`.
- AI: `get_funnel` переводится на реальный `FunnelMetricsService` (таблица
  и сводка), `get_reviews_summary` — на синхронизированные отзывы
  (EF-репозиторий `IReviewInsightsRepository`); mock-репозиторий остаётся
  только для тестов/явного dev-флага при отсутствии данных. Промпты, eval и
  unit/integration-тесты обновляются.
- `get_reviews_summary`/`get_funnel` возвращают `available=false`, если за
  период нет данных; существующие guardrails сохраняются.

### Персистенция и API-контракты

- Миграция `AddSprint7DashboardsAlerts`: таблицы `funnel_daily`, `reviews`,
  `questions`, `search_query_daily`, `finance_operations`, `supplies`,
  `competitor_prices`, `alert_rules`, `alerts`, `cost_imports`; колонки
  счётчиков `sync_runs`; snake_case, `Guid` v7, `numeric(18,2)`,
  `timestamptz`, уникальные индексы естественных ключей и индексы выборок.
- `Contracts`: контракты дашбордов, алертов, импорта себестоимости;
  обновление `SyncContracts` (счётчики/свежесть). Ответы — плоские DTO,
  даты ISO UTC/даты `yyyy-MM-dd`, проценты числами.
- Фронтенд: общий компонент фильтров `app-dashboard-filters` и
  `ChartValueFormat` расширяется `'percent'`/`'number'` при необходимости;
  шесть новых страниц (`/dashboards/funnel`, `/dashboards/reviews`,
  `/dashboards/search`, `/dashboards/finance`, `/dashboards/supplies`,
  `/dashboards/prices`), карточки хаба, `start_param`, back-button,
  каталог маршрутов; `/costs`; секция алертов в `/settings`; новые пункты
  выбора типа отчёта. Стили — в глобальном `styles.scss` с учётом бюджета
  компонентных стилей; mobile 375px, light/dark, focus-visible, touch ≥44px,
  `tabular-nums`, scroll-регионы таблиц.

## Задачи

- [x] **Task 1. Общие модели синхронизации и контракты клиентов WB/Ozon.**
  Добавить общие записи аналитики (`FunnelStat`, `ReviewStat`, `QuestionStat`,
  `SearchQueryStat`, `FinanceOperationStat`, `SupplyStat`,
  `CompetitorPriceStat`), методы в `IWbClient`/`IOzonClient`, расширить
  `SyncCounts`/`SyncRun` и тесты. Сначала падающие unit-тесты контрактов.
- [x] **Task 2. Core: расчёты шести дашбордов.**
  Чистые калькуляторы и сервисы с интерфейсами репозиториев: воронка, отзывы
  и вопросы, поиск, финансы/сверка/юнит-экономика, поставки, цены и
  конкуренты; валидация фильтров, периоды/сравнения, серии, сортировки,
  темы отзывов, статусы сверки и цен. Unit-тесты на граничные случаи
  (нулевые знаменатели, пустые данные, фильтры, сравнение периодов).
- [x] **Task 3. Core: алерты.**
  `AlertRule`, `AlertEvent`, валидация, `AlertService` (CRUD + `CheckAsync`
  с кулдауном, доставкой и журналом), расчёт всех типов правил через
  сервисы метрик, `ISyncRunRepository.CountFailedSinceAsync`. Unit-тесты:
  срабатывание/несрабатывание каждого типа, кулдаун, отключённые правила,
  получатели, ошибки доставки, валидация, пустые данные.
- [x] **Task 4. Core: импорт себестоимости.**
  `CostImport`, `ICostImportRepository`, `ICostImportFileReader`,
  `CostImportService`: валидация файла/строк, upsert, частичный импорт,
  журнал, лимиты. Unit-тесты с fake reader/repository: успех, обновление,
  дубль в файле, ошибки строк, пустой файл, лимиты.
- [x] **Task 5. Infrastructure: EF-схема, репозитории и миграция.**
  Сущности/конфигурации/`DbSet` для 10 таблиц и новых колонок `sync_runs`;
  `FunnelRepository`, `ReviewsRepository` (+ реализация
  `IReviewInsightsRepository` на реальных отзывах), `SearchRepository`,
  `FinanceRepository`, `SuppliesRepository`, `PricesRepository`,
  `AlertRepository`, `CostImportRepository`, `MetricsRepository`/
  `SyncStatusService` расширения; миграция `AddSprint7DashboardsAlerts`.
  Integration-тесты репозиториев и constraint/upsert-поведения на PostgreSQL.
- [x] **Task 6. Интеграции WB/Ozon и синхронизация.**
  Mock-генераторы (детерминированные, 30 дней, 12 товаров, разные сценарии
  отзывов/возвратов/штрафов/поставок/цен конкурентов), live-клиенты,
  JSON-парсеры, rate-limiter методы/опции, `SyncUpsertStore` для новых
  сущностей, новые стадии в `WbSyncRunner`/`OzonSyncRunner` с пропуском
  опциональных источников по 401/403/404, счётчики/свежесть. Unit-тесты
  mock/парсеров/rate-limiter, WireMock live-тесты, integration-тесты
  синхронизации (идемпотентность, повторный запуск, skip 403).
- [x] **Task 7. API дашбордов, алертов и импорта.**
  `DashboardEndpoints` + 6 endpoint'ов/контрактов/мапперов; `AlertEndpoints`
  (rules CRUD, check, events); `CostEndpoints` (`import`, `imports`,
  `import/template`); регистрация сервисов/репозиториев; логи событий
  2084–2099/2150+ без секретов; `MetricRegistry`/summary `notAvailable`
  обновление. Integration-тесты API (auth, фильтры, валидация, 400/404/409,
  права/allowlist, ответы).
- [x] **Task 8. Отчёты и XLSX.**
  Новые типы в `ReportJob`, `ReportService.NormalizeType`,
  `ReportProcessor`, `XlsxReportExporter` (KPI/серии/таблицы),
  контракты/UI-список типов; тесты документов/XLSX и интеграционные тесты
  отчётов для новых типов.
- [x] **Task 9. AI-инструменты, eval и бот.**
  `AiToolCatalog`/`AiToolSession`: реальные `get_funnel` и
  `get_reviews_summary`, новые типы `generate_report`, `MockChatClient`/
  промпты/схемы/дайджест; DI AI-слоя (EF-репозиторий отзывов, сервис
  воронки); eval-набор и AI unit/integration-тесты; `TelegramBotService`:
  `/alerts`, `/sync`, `/settings`, `/costs` и обновлённый `/help`; тесты
  команд и доставки.
- [x] **Task 10. Jobs: Quartz-задача алертов.**
  `AlertCheckJob`, `AlertsScheduling`/валидация конфигурации, регистрация в
  `AddSyncJobs`/hosted service, Dev-сид правил; unit/integration-тесты
  планировщика и идемпотентной проверки.
- [x] **Task 11. Frontend: дашборды и навигация.**
  `DashboardFilters`/`app-dashboard-filters`, расширение `LineChart` при
  необходимости, 6 страниц + API-сервисы/модели + specs, хаб, маршруты,
  shell (start_param/back/подсветка), `AskAiButton`, Reports-типы,
  обновление существующих specs.
- [x] **Task 12. Frontend: себестоимость и алерты.**
  `CostsApi`/`CostsPage` (`/costs`) со скачиванием шаблона, загрузкой,
  ручной формой, историей, журналом; `AlertsApi` и секция алертов в
  Settings; ссылки навигации; глобальные стили; specs + адаптивность 375px,
  light/dark, доступность.
- [x] **Task 13. Документация, демо и финальная проверка.**
  ADR 0011, `docs/metrics.md` (финансы/юнит-экономика/новые дашборды/
  алерты), `docs/ai.md`, `README.md` (Sprint 7, API, конфиг, ограничения),
  `CHANGELOG.md`, отметки в `docs/tasks/sprint-7.md`, `scripts/seed-demo.sh`
  (новые шаги: дашборды, импорт себестоимости, проверка алертов, бот),
  `dotnet format`, EF pending-check, полный backend/frontend прогон,
  браузерная проверка 375px light/dark, `docker compose config`.

## Проверка и Definition of Done

- Backend: `dotnet build backend/MpAnalytics.sln -c Release`,
  `dotnet test ... --no-build`, `dotnet format ... --verify-no-changes`,
  `dotnet ef migrations has-pending-model-changes ...`; новые unit и
  integration тесты зелёные, миграция создаётся и применяется на чистой БД.
- Frontend: `npm run lint`, `npm run format:check`, `npm test -- --watch=false`,
  `npm run build`; production-бюджет стилей не превышен.
- Демо: `./scripts/dev-up.sh`, `./scripts/seed-demo.sh` проходит все шаги,
  `/health` зелёный; Mini App открывается на 375px в light/dark, все 10
  дашбордов, импорт себестоимости и алерты работают с mock-данными.
- Документы: ADR 0011, метрики, README, CHANGELOG, задача отмечена;
  коммиты conventional, ветка `feat/sprint-7-dashboards-alerts`, без пуша и
  merge в `main` без явного разрешения.
