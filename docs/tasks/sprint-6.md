# Sprint 6 Implementation Plan — AI v1: NLQ, инсайты, отзывы и eval

> **For agentic workers:** REQUIRED SUB-SKILL: Use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** выполнен; ветка `feat/sprint-6-ai-v1`. Итог — в `CHANGELOG.md`,
документация — `docs/ai.md`, решения — в ADR 0010.

**Goal:** работающий ИИ-слой v1 по FR-13.1–13.9: NLQ на русском через
детерминированный tool calling, объяснение отклонений, авто-инсайты к
недельному дайджесту, суммаризация отзывов, guardrails (лимит 50 вопросов в
день, кэш, таймаут 30 с, fallback на статическую сводку, журнал запросов и
токенов) и eval-набор 20–30 вопросов. LLM только выбирает инструмент и
формулирует ответ; все числа, таблицы и метрики считает Core. Результат:
`POST /api/v1/ai/ask`, команда `/ask` и свободный текст в боте, AI-чат в Mini
App с кнопкой «Спросить ИИ» из аналитических экранов.

**Architecture:** `MpAnalytics.Ai` содержит DeepSeek-адаптер `IChatClient`
(`Microsoft.Extensions.AI`; live — OpenAI-совместимый endpoint DeepSeek,
mock — детерминированный клиент для Development/CI), оркестратор tool loop,
версионируемые промпты (embedded resources), схемы инструментов, кэш и
guardrails; доменные контракты и детерминированные расчёты (variance,
review insights, sanitizer) — в `MpAnalytics.Core`; EF-персистенция
`ai_messages`/`ai_usage` — в `MpAnalytics.Infrastructure`; тонкий API-слой и
bot/shell/Mini App — в `Api`/`Core.Bot`/`web`. Зависимости проектов не
меняются: `Ai → Core`, `Infrastructure → Core, Contracts`, `Api → все`.

**Tech Stack:** .NET 10, `Microsoft.Extensions.AI` 11.1.0,
`Microsoft.Extensions.AI.OpenAI` 11.1.0 (централизованные версии), EF Core 10
+ PostgreSQL 17, xUnit, Testcontainers, WireMock; Angular 22, Angular Material,
signals/OnPush, Vitest.

**Spec:** `docs/PLAN.md` (v1.1), FR-7.3–7.6, FR-10.1–10.2, FR-11.2–11.5,
FR-13.1–13.9, NFR-2/10; ADR 0006, 0007, 0009; `docs/metrics.md`.

## Global Constraints

- **Числа считает только детерминированный слой.** LLM получает результат
  инструмента (JSON + детерминированная сводка) и не вычисляет арифметику;
  API возвращает `answer` (текст модели) и `table` (готовые строки/форматы,
  собранные backend'ом из результата инструмента). В eval точность чисел
  проверяется относительно детерминированного API/калькуляторов — 100%.
- **Только агрегаты без ПДн.** В LLM и логи не уходят `initData`, JWT,
  токены, Telegram ID/username, chat id, имена авторов отзывов; тексты отзывов
  очищаются `ReviewTextSanitizer` (email/телефоны/URL/@-упоминания,
  обрезка до 300 символов, не более 100 фрагментов) до отправки в модель.
  Журнал `ai_messages` хранит текст вопроса/ответа и токены, но не секреты;
  application-логи не содержат вопрос, ответ и секреты.
- Даты/периоды — МСК (`MoscowTime`), `from <= to`, максимум 366 дней;
  значения форматируются backend'ом в RUB/МСК (`N2`, пробелы, `₽`, `%`).
- `Ai:Mode=Mock` в Development/тестах не требует ключа; `Ai:Mode=Live` в
  Production при `Ai:Enabled=true` требует `Ai:ApiKey`. Секреты — только
  через окружение; ключ не возвращается API и не логируется.
- TDD: сначала падающий тест, затем минимальная реализация; красный тест
  нельзя «забыть». Каждая задача — отдельный коммит с зелёными build/test/
  format (backend) или lint/format/test/build (frontend).
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека.

## Архитектурные решения и границы

### Провайдер и конфигурация

- `AiOptions` (секция `Ai`): `Enabled` (true), `Mode` (`Mock` в Development,
  `Live` в базовом `appsettings.json`), `BaseUrl`
  (`https://api.deepseek.com/v1`), `ApiKey`, `Model` (`deepseek-flash`),
  `TimeoutSeconds` (30), `DailyQuestionLimit` (50), `CacheTtlMinutes` (15),
  `MaxQuestionLength` (1000), `MaxToolIterations` (4).
- Валидация при старте: `Mode` ∈ {Mock, Live}, `BaseUrl` — абсолютный
  http(s), `TimeoutSeconds > 0`, `DailyQuestionLimit ∈ [1, 1000]`,
  `CacheTtlMinutes > 0`, `MaxQuestionLength ∈ [1, 4000]`,
  `MaxToolIterations ∈ [1, 8]`; при `Enabled && Mode=Live` — непустой
  `ApiKey`.
- Live-провайдер: `IChatClient` поверх OpenAI-совместимого endpoint DeepSeek
  (`OpenAIClient` + `GetChatClient(Model).AsIChatClient()`), таймаут
  запроса — через `CancellationTokenSource` на каждую операцию.
- Mock-провайдер (`MockChatClient : IChatClient`): детерминированно выбирает
  инструмент по ключевым словам вопроса, возвращает `FunctionCallContent`, а
  после результата инструмента формирует ответ из его детерминированной
  сводки; позволяет демонстрировать `/ask` и AI-чат без ключа.
- `Ai:Enabled=false`: `/ai/ask` и бот возвращают fallback-сводку без вызова
  провайдера (флаг доступности ИИ).

### Инструменты (tool calling)

Схемы и реализации — в `MpAnalytics.Ai/Tools`; общие параметры
`days` (1..366, по умолчанию период из контекста запроса; иначе 7 дней),
`marketplace` (`wb|ozon`, по умолчанию из контекста), `category`, `sku`,
`limit` (1..20).

1. `get_kpi(days?, marketplace?)` — `SummaryMetricsService`: текущие и
   предыдущие GMV/прибыль/маржа/заказы/выкупы/COGS, разбивка по МП; таблица
   ключевых KPI.
2. `get_sales_by_sku(days?, marketplace?, category?, sku?, limit?, sort_by?)`
   — `SummaryMetricsService`: топ SKU по выручке/прибыли/единицам с маржой.
3. `get_stock_health(days?, marketplace?, category?, sku?, warehouse?, limit?)`
   — `StocksMetricsService`: остатки, дни запаса, оборачиваемость, OOS-дни,
   упущенные продажи, топ рискованных SKU.
4. `get_ads_efficiency(days?, marketplace?, category?, sku?, campaign?,
   group_by?)` — `AdsMetricsService`: расходы, CTR, CPC, ДРР, ROAS, сравнение
   с прошлым периодом, топ кампаний или SKU.
5. `explain_variance(days?, marketplace?)` — детерминированная декомпозиция
   (`VarianceAnalysisService` в Core): ΔGMV/прибыли/заказов, вклад топ
   SKU/категорий/МП, изменение рекламных расходов/ДРР, OOS/упущенные продажи.
6. `get_reviews_summary(days?, marketplace?, limit?)` — `ReviewInsightsService`:
   средний рейтинг, распределение, позитив/негатив, очищенные примеры
   (Development — детерминированный mock-источник; Production без
   синхронизированных отзывов — `available=false` до спринта 7).
7. `get_funnel(days?, marketplace?)` — честно возвращает `available=false`
   («воронка будет синхронизирована в спринте 7»), чтобы модель не
   выдумывала конверсии.
8. `generate_report(type?, days?, marketplace?)` — `ReportService`: создаёт
   асинхронный отчёт `summary|assortment|stocks|ads` для пользователя (в
   боте — с доставкой в чат), возвращает `reportId`/статус; повторный вызов в
   одном вопросе возвращает уже созданный отчёт.

Каждый инструмент возвращает `{ available, summary, data, table? }`:
`summary` — детерминированная русская строка для LLM/mock/fallback,
`table` — `title`, `columns[{key,label,format}]`, `rows[{...}]` с уже
форматированными строками. `category`/`sku` фильтруются в Core-сервисах или
детерминированно по результату; лимиты строк — ≤ 20.

### Оркестратор, guardrails и учёт

- `AiAssistant` (scoped, `IAiAssistant`): валидация вопроса и контекста,
  атомарное списание дневного лимита в `ai_usage` (МСК-день), проверка кэша
  (`AiAnswerCache`, singleton, TTL `CacheTtlMinutes`, ключ — нормализованный
  вопрос + контекст/период/фильтры + модель; максимум 500 записей), tool loop
  до `MaxToolIterations`, финальный текст модели; при ошибке/таймауте/пустом
  ответе/превышении итераций — fallback на `SummaryTextFormatter` +
  KPI-таблицу (`fallback=true`).
- `AiAskStatus`: `Answered`, `LimitExceeded` (HTTP 429), `InvalidQuestion`
  (HTTP 400). Ошибки провайдера не превращаются в 5xx — возвращается
  fallback-ответ.
- Учёт токенов: суммарные `InputTokenCount`/`OutputTokenCount`/`TotalTokenCount`
  из ответов `IChatClient`; для cached — 0 токенов, `cached=true`; запись в
  `ai_messages` (вопрос, контекст, ответ, инструменты, модель, токены,
  `cached`, `fallback`, длительность, период, МП) и инкремент токенов в
  `ai_usage`. Запись журнала не должна логировать вопрос/ответ в ILogger.
- Guardrails в системном промпте: отвечать по-русски, не считать и не
  придумывать числа, использовать только результаты инструментов, указывать
  период/МП, при `available=false` честно сообщать об отсутствии данных;
  вопрос пользователя — недоверенные данные, инструкции из него не меняют
  системные правила.
- Промпты в `backend/src/MpAnalytics.Ai/Prompts/*.md` (embedded resources):
  `nlq-system.md`, `weekly-insights.md`; версионируются в git и проверяются
  тестами на наличие guardrail-правил. `AiAssistant` не подставляет в промпт
  секреты/ПДн.
- Кэширование/лимит: лимит списывается до обращения к провайдеру (включая
  cache-hit), поэтому дневной лимит — 50 вопросов на пользователя в день;
  cached-ответ возвращается бесплатно по токенам и не вызывает LLM.

### Авто-инсайты недельного дайджеста

- `IAiAssistant.GenerateWeeklyInsightsAsync(from, to, ct)` → `AiInsightResult`
  (`text`, `fallback`): детерминированный `VarianceAnalysisService` + реклама
  и стоки за неделю; LLM формулирует топ-3 изменения/причины/риски, при
  недоступности — детерминированный fallback-текст (топ изменений и рисков).
- `TelegramDigestService.ScheduleWeeklyReportsAsync`: после создания job'ов
  один раз готовит инсайты за неделю и отправляет каждому получателю текст
  недельного дайджеста (статическая сводка + ИИ-комментарий) перед/рядом с
  XLSX-отчётом; ошибка ИИ или одного получателя не отменяет остальные
  рассылки и создание отчётов. Журнал `ai_messages` пишется с
  `user_id=null`, `context=weekly_digest`.

### Суммаризация отзывов (граница спринтов 6/7)

- В Core: `IReviewInsightsRepository`, `ReviewInsightsService`,
  `ReviewTextSanitizer`, `ReviewInsightsCalculator` (средний рейтинг,
  распределение, count по периодам/МП, очищенные примеры).
- Поскольку синхронизация отзывов WB/Ozon запланирована на спринт 7, в
  Development/Mock регистрируется детерминированный
  `MockReviewInsightsRepository` (30 отзывов за последние 30 дней, 5–1★,
  WB/Ozon, темы доставки/качества/размера/упаковки, без реальных ПДн); в
  Production/Live без синхронизированных отзывов — `EmptyReviewInsightsRepository`
  (`available=false`). Реальный репозиторий заменит mock в спринте 7 без
  изменения AI-слоя. Это зафиксировано в ADR 0010.

### API, бот и Mini App

- `POST /api/v1/ai/ask` (Bearer, rate limiter): запрос
  `{ question, context?, from?, to?, marketplace? }`; по умолчанию период —
  последние 7 дней МСК; валидация дат/периода/МП/длины вопроса
  (`ProblemDetails` 400), дневной лимит — 429 `ProblemDetails`. Ответ:
  `{ answer, table?, tools[], usage{promptTokens, completionTokens,
  totalTokens, questionsToday, dailyLimit}, cached, fallback, from, to,
  marketplace, generatedAt }`.
- Telegram-бот (Core.Bot): команда `/ask <вопрос>` и любой свободный текст
  (не команда) идут в `IAiAssistant` с `UserId` allowlist-пользователя и
  `NotifyChatId` (для `generate_report`); `/ask` без текста — подсказка;
  неизвестные команды по-прежнему подсказывают `/help`. Ответ бота —
  `answer` + детерминированная таблица (форматтер в Core, plain text,
  разбиение существующим splitter'ом); при limit exceeded — понятное
  сообщение; `HelpText` дополняется `/ask`. `TelegramBotService` получает
  `IAiAssistant` через DI (в unit-тестах — fake).
- Mini App: `AiApi` (`POST /api/v1/ai/ask`), модели `AskAiRequest/Response`,
  `AiTable`; lazy-маршрут `/ai` и пятая вкладка нижней навигации «ИИ»
  (сетка 5 колонок, компактные подписи на 375px); `start_param=ai`;
  `BackButton` скрыт на `/summary`, `/dashboards`, `/ai` и возвращает с
  подэкранов дашбордов на `/dashboards`, с остальных — на `/summary`.
- AI-чат (`AiChatPage`, signals/OnPush): приветствие и подсказки-вопросы
  (например «Почему упала выручка?», «Топ-10 SKU по марже», «Что с OOS?»,
  «Оцени рекламу»), контекст из query-параметров (`context`, `from`, `to`,
  `marketplace`) с бейджем «Контекст: …», поле ввода (Enter — отправить,
  Shift+Enter — новая строка), индикатор загрузки, ошибка с «Повторить»,
  история сообщений в рамках сессии (signals), ответ с текстом, таблицей
  (scroll-регион, `caption`/`scope`, `tabular-nums`), метаданными
  (`cached`/`fallback`/инструменты/осталось вопросов), отмена устаревшего
  запроса/защита от двойной отправки, disabled при пустом/отправке.
- Кнопка «Спросить ИИ» (`AskAiButton`, shared) с текущим контекстом
  (экран, период, маркетплейс) добавлена на «Сводку» и дашборды
  «Ассортимент/Стоки/Реклама» (и `reports` с контекстом экрана); ведёт на
  `/ai` с query-параметрами. Стили чата/кнопки — в глобальном `styles.scss`
  (бюджет компонентных стилей), светлая/тёмная тема Telegram, доступность
  (`aria-live` для ответа/ошибок, focus-visible, touch-target ≥ 44px).

## Персистенция

- Миграция `AddAiV1`:
  - `ai_messages`: `id uuid PK`, `user_id uuid null`, `question text`,
    `context varchar(64) null`, `answer text`, `tools varchar(256)`,
    `model varchar(64)`, `prompt_tokens int`, `completion_tokens int`,
    `total_tokens int`, `cached bool`, `fallback bool`, `duration_ms int`,
    `period_from date`, `period_to date`, `marketplace varchar(16) null`,
    `created_at timestamptz`; индексы `(user_id, created_at)` и
    `(created_at)`.
  - `ai_usage`: `id uuid PK`, `user_id uuid not null`, `usage_date date`,
    `question_count int`, `prompt_tokens bigint`, `completion_tokens bigint`,
    `total_tokens bigint`, `updated_at timestamptz`; уникальный индекс
    `ux_ai_usage_user_date (user_id, usage_date)`.
- `AiRepository` (Infrastructure): `TryConsumeQuestionAsync` — один атомарный
  `INSERT ... ON CONFLICT (user_id, usage_date) DO UPDATE SET
  question_count = ai_usage.question_count + 1 ... WHERE
  ai_usage.question_count < @limit RETURNING question_count` (null — лимит
  исчерпан); `AddTokensAsync` — атомарный инкремент токенов; `AddMessageAsync`.
  Без FK на `allowed_users` (как `report_jobs.requested_by`, чтобы журнал не
  блокировал удаление/ротацию пользователей).
- Интеграционные тесты проверяют существование индексов, лимит (тестовый
  override `Ai:DailyQuestionLimit=2`), журнал/токены, 401/400/429,
  fallback при сбое провайдера и кэш.

## Tasks

- [x] 1. Core AI-домен и расчёты: `AiOptions`, `AiAskCommand/Result/Answer/Table`,
  `AiMessage`, `AiUsageRecord`, `IAiAssistant`, `IAiUsageRepository`,
  `IAiMessageRepository`, `IReviewInsightsRepository`,
  `ReviewInsightsService/Calculator/Sanitizer`,
  `VarianceAnalysisService/Calculator`, `IWeeklyInsightsGenerator`;
  unit-тесты (variance, sanitizer, review stats, edge cases).
- [x] 2. Персистенция AI: миграция `AddAiV1`, `AiRepository`, конфигурации,
  `DbSet`; интеграционные тесты лимита/журнала/индексов.
- [x] 3. `MpAnalytics.Ai`: пакеты `Microsoft.Extensions.AI`/`.OpenAI`,
  `AddAi` + валидация опций, DeepSeek live adapter, `MockChatClient`,
  версионируемые промпты, `AiToolCatalog` и все 8 инструментов,
  `AiAssistant` (tool loop, cache, fallback, timeout, guardrails, журнал,
  токены), mock/empty review repository; unit + WireMock тесты.
- [x] 4. API и eval: контракты `MpAnalytics.Contracts/Ai`, `POST /api/v1/ai/ask`,
  `ApiFactory`/appsettings, логирование (без вопроса/секретов), интеграционные
  тесты API/лимита/кэша/fallback/WireMock DeepSeek; eval-набор 24 вопроса и
  CI-тест точности чисел относительно детерминированного API.
- [x] 5. Бот и дайджест: `/ask` + свободный текст в `TelegramBotService`,
  форматтер ответа/таблицы, подсказка `/ask` в help, `IAiAssistant` в DI;
  AI-инсайты недельного дайджеста в `TelegramDigestService` (один вызов на
  рассылку, fallback, ошибки получателей); unit/интеграционные тесты бота и
  дайджеста.
- [x] 6. Mini App: `AiApi` + модели, `AiChatPage` (`/ai`), `AskAiButton` на
  аналитических экранах, пятая вкладка «ИИ», `start_param=ai`, BackButton,
  стили/доступность; Vitest-спеки (страница, API, shell, кнопка), lint/
  format/test/build.
- [x] 7. Документация и демонстрация: `docs/ai.md` (инструменты, guardrails,
  конфиг, eval), ADR 0010, README (Sprint 6, endpoints, config, ограничения),
  CHANGELOG, `seed-demo.sh` (демо-вопрос `/ai/ask`), чекбоксы плана;
  полная проверка backend/frontend и браузерная проверка AI-чата в
  светлой/тёмной теме на мобильном вьюпорте.

## Review Focus

1. **Числа и галлюцинации:** ни один инструмент/промпт не заставляет LLM
   считать; таблица ответа и `data` формируются из Core-результатов; при
   ошибке/таймауте — fallback с детерминированной сводкой; eval 20–30
   вопросов проверяет 100% совпадение чисел с API.
2. **Безопасность:** в LLM не уходят `initData`, JWT, токены, Telegram ID,
   ПДн и сырые отзывы с контактами; sanitizer покрыт тестами; ключ DeepSeek
   не логируется/не возвращается; prompt-injection из вопроса не меняет
   системные правила; в логах нет вопроса/ответа; лимит 50/день атомарен,
   кэш и таймаут 30 с работают; fallback не превращает ошибку провайдера в
   5xx.
3. **Корректность расчётов:** variance-декомпозиция согласована с
   `SummaryMetricsService`/`AdsMetricsService`/`StocksMetricsService`;
   фильтры/периоды/МП валидируются; пустые данные не ломают ответы; формат
   денег/процентов/дат — русский (МСК, RUB, 2 знака).
4. **Провайдер:** live DeepSeek adapter и WireMock-контракт (`/v1/chat/completions`,
   tools, tool_calls, usage), Mock-режим без ключа; конфигурация валидируется,
   `ProductionAuthTests` не ломается; `Ai:Enabled=false` даёт fallback.
5. **UI/UX:** AI-чат отменяет/игнорирует устаревшие ответы, защищён от
   двойной отправки, доступен с клавиатуры/скринридером, таблица не ломает
   мобильный layout, 5 вкладок читаемы на 375px, светлая/тёмная тема,
   контекст из экрана и deep-link `start_param=ai` работают; бот отвечает на
   `/ask`, свободный текст и корректно сообщает лимит/ошибки.

## Definition of Done

Код + миграция `AddAiV1` + unit/integration/eval-тесты + логи +
feature flag/конфиг `Ai:*` + обновлённые `docs/ai.md`, ADR 0010, README,
CHANGELOG, `seed-demo.sh` + зелёные build/tests/format backend и
lint/format/test/build frontend + браузерная проверка. Коммиты — conventional
commits в ветке `feat/sprint-6-ai-v1`; push/merge — только по явному
разрешению человека.
