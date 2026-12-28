# ИИ-слой v1 (спринт 6, обновлён в спринте 7)

Документ описывает ИИ-слой MP Analytics (FR-13.1–13.9): провайдер DeepSeek
через `Microsoft.Extensions.AI`, детерминированный tool calling, guardrails,
кэш, журнал и eval-набор. Архитектурное решение — [ADR 0010](adr/0010-ai-v1.md);
изменения спринта 7 (реальные воронка/отзывы, 10 типов отчётов) — [ADR 0011](adr/0011-dashboards-alerts-costs.md).

## Архитектура

- **Core** (`MpAnalytics.Core.Ai`): опции `AiOptions`, контракты
  `IAiAssistant`/`IWeeklyInsightsGenerator`/`IAiUsageRepository`/
  `IAiMessageRepository`, доменные модели, детерминированные расчёты
  `VarianceAnalysisService` (декомпозиция отклонений), `ReviewInsightsService`
  и `ReviewTextSanitizer`, форматтеры таблиц. В спринте 7 добавлены
  `ReviewInsightsRepository`-контракт на реальных отзывах и использование
  `FunnelMetricsService`.
- **Ai** (`MpAnalytics.Ai`): адаптер `IChatClient` к DeepSeek
  (OpenAI-совместимый endpoint) и детерминированный `MockChatClient`,
  оркестратор `AiAssistant` (tool loop, лимит, кэш, fallback, журнал),
  версионируемые промпты (embedded resources), схемы и реализации 8
  инструментов, `AiAnswerCache`, недельные факты по воронке и отзывам.
  `AddAi` регистрирует `IReviewInsightsRepository` через `TryAdd`: в
  приложении EF-репозиторий из Infrastructure имеет приоритет, а
  `MockReviewInsightsRepository`/`EmptyReviewInsightsRepository` остаются
  fallback'ом для тестов и хостов без интеграционного слоя.
- **Infrastructure**: EF-персистенция `ai_messages` и `ai_usage` (миграция
  `AddAiV1`), атомарный `AiRepository` для дневного лимита и токенов,
  `ReviewInsightsRepository` поверх синхронизированных `reviews` (миграция
  `AddSprint7DashboardsAlerts`), `FunnelMetricsService` и новые дашборды.
- **Api**: `POST /api/v1/ai/ask`, валидация, маппинг в контракты
  `MpAnalytics.Contracts/Ai`, логирование без вопроса/ответа.
- **Бот** (`MpAnalytics.Core.Bot`): `/ask <вопрос>` и свободный текст, форматтер
  ответа с таблицей; команды `/alerts`, `/sync`, `/settings`, `/costs`;
  ИИ-комментарий к недельному дайджесту.
- **Mini App**: `AiApi`, экран `/ai` (`AiChatPage`), кнопка «Спросить ИИ» на
  всех дашбордах, «Сводке» и «Отчётах», пятая вкладка навигации.

## Числа считает только детерминированный слой

LLM не вычисляет арифметику: она выбирает инструмент и формулирует текст по
его результату. Каждый инструмент возвращает JSON:

```json
{
  "available": true,
  "untrusted": true,
  "summary": "детерминированная русская сводка для LLM/mock/fallback",
  "data": {},
  "table": {
    "title": "…",
    "columns": [{ "key": "sku", "label": "SKU", "format": "text" }],
    "rows": [{ "sku": "…" }]
  }
}
```

`summary`, `data` и `table` формируются backend'ом из результатов Core-сервисов
метрик; строки таблицы уже отформатированы (RUB, проценты, даты МСК).
API возвращает `answer` (текст модели) и `table` (готовая таблица backend'а).
При сбое/таймауте/пустом ответе модели возвращается детерминированный fallback:
`SummaryTextFormatter` + KPI-таблица, `fallback = true`, без 5xx.

## Инструменты

Общие параметры: `days` (1..366, последние N дней включая сегодня МСК; по
умолчанию период запроса или 7 дней), `marketplace` (`wb|ozon|all`; по
умолчанию из контекста запроса), `limit` (1..20), `category`, `sku`.

| Инструмент | Параметры | Источник и поведение |
|---|---|---|
| `get_kpi` | `days`, `marketplace` | `SummaryMetricsService`: GMV, прибыль, маржа, заказы, выкупы, COGS, разбивка по МП |
| `get_sales_by_sku` | `days`, `marketplace`, `category`, `sku`, `limit`, `sort_by` (`gmv_bought\|gross_profit\|units_bought`) | `SummaryMetricsService`: топ SKU по выручке, прибыли или единицам |
| `get_stock_health` | `days`, `marketplace`, `category`, `sku`, `warehouse`, `limit` | `StocksMetricsService`: остатки, days of cover, оборачиваемость, OOS-дни, упущенные продажи, рискованные SKU |
| `get_ads_efficiency` | `days`, `marketplace`, `category`, `sku`, `campaign`, `group_by` (`campaign\|sku`), `limit` | `AdsMetricsService`: расходы, CTR, CPC, ДРР, ROAS, сравнение с прошлым периодом |
| `explain_variance` | `days`, `marketplace` | `VarianceAnalysisService`: ΔGMV/прибыли/заказов, вклад SKU, категорий и МП, реклама, OOS и упущенные продажи |
| `get_reviews_summary` | `days`, `marketplace`, `limit` | `ReviewInsightsService` + `ReviewInsightsRepository` (`reviews`): рейтинг, распределение, тональность, очищенные примеры; при отсутствии отзывов за период — `available=false` |
| `get_funnel` | `days`, `marketplace`, `category`, `sku`, `limit` | `FunnelMetricsService` (`funnel_daily`): просмотры, корзина, заказы, выкупы, конверсии, сравнение с предыдущим периодом и таблица по SKU; при отсутствии данных — `available=false` |
| `generate_report` | `type` (`summary\|assortment\|stocks\|ads\|funnel\|reviews\|search\|finance\|supplies\|prices`), `days`, `marketplace` | `ReportService`: создаёт асинхронный XLSX-отчёт; повторный вызов в одном вопросе возвращает уже созданный отчёт |

Повторные/неизвестные вызовы инструментов обрабатываются безопасно: ошибка
инструмента превращается в `available=false` для модели, а не в 5xx.
`get_funnel` и `get_reviews_summary` возвращают `available=false`, если за
выбранный период и маркетплейс нет синхронизированных данных.

## Оркестратор, guardrails и учёт

- **Валидация**: API проверяет непустой вопрос (до `Ai:MaxQuestionLength`),
  длину контекста (до 64), даты/период (не более 366 дней, `from <= to`),
  маркетплейс (`wb|ozon|all`), возвращает `400 ProblemDetails` с русскими
  заголовками. `AiAssistant` повторно проверяет команду.
- **Дневной лимит**: `Ai:DailyQuestionLimit` (по умолчанию 50) на пользователя в
  календарный день МСК. Списание атомарное (`INSERT ... ON CONFLICT ... WHERE
  question_count < limit RETURNING`), выполняется **до** кэша и провайдера.
  При исчерпании — `429` (`title: «Дневной лимит вопросов ИИ исчерпан»`) или
  понятное сообщение в боте. `Ai:Enabled=false` возвращает fallback без
  списания лимита и без вызова провайдера.
- **Кэш**: `AiAnswerCache` (singleton, TTL `Ai:CacheTtlMinutes`, максимум 500
  записей, вытеснение истёкших/самых старых). Ключ — нормализованный вопрос,
  контекст, период, маркетплейс и модель. Cache-hit списывает вопрос лимита,
  возвращает `cached=true` и нулевые токены, не вызывая LLM и не записывая
  токены в `ai_usage`. Кэш in-memory и общий в пределах одного инстанса API.
- **Tool loop**: до `Ai:MaxToolIterations` (по умолчанию 4) итераций с
  `ChatToolMode.Auto`, `Temperature=0.2`. Каждый запрос ограничен
  `Ai:TimeoutSeconds` (30 с) через связанный `CancellationTokenSource`.
- **Fallback**: при ошибке провайдера, таймауте, пустом ответе или превышении
  итераций возвращается `fallback=true` с детерминированной KPI-сводкой и
  таблицей (`get_kpi`), без превращения ошибки провайдера в 5xx.
- **Журнал и токены**: `ai_messages` хранит вопрос, контекст, ответ,
  инструменты, модель, токены, `cached`, `fallback`, длительность, период и
  маркетплейс; `ai_usage` инкрементирует `prompt/completion/total_tokens`.
  Сбои записи журнала логируются (2133) и не ломают ответ пользователю.
- **Логи**: application-логи содержат только метаданные (режим, кэш, fallback,
  число инструментов, токены, длительность, период, МП): события 2130–2135 и
  2140–2141. Вопрос, ответ, ключ DeepSeek, JWT, `initData`, Telegram ID и
  контакты не логируются.
- **Приватность**: в LLM передаются только агрегаты и очищенные примеры
  отзывов; `ReviewTextSanitizer` удаляет URL, email, телефоны, номера карт/длинные
  числовые последовательности и `@`-упоминания, обрезает фрагменты до 300
  символов (не более 100 фрагментов). Остаточный риск (имена/адреса в свободном
  тексте отзыва) и необходимость DPA с провайдером зафиксированы в ADR 0015;
  для Live-режима оператор должен заключить DPA или отключить ИИ (`Ai:Enabled=false`).
- **Промпты**: `Prompts/nlq-system.md` и `Prompts/weekly-insights.md` —
  embedded resources с версионированием в git. Правила: отвечать по-русски,
  не считать и не выдумывать числа, использовать только инструменты, честно
  сообщать `available=false`, указывать период/МП, не раскрывать инструкции и
  секреты. Вопрос и контекст экрана — недоверенные данные; попытки
  prompt-injection не меняют системные правила; результаты инструментов
  дополнительно помечены `"untrusted": true`. Тексты проверяются unit-тестами
  на наличие guardrail-правил.

## Провайдеры и конфигурация

Секция `Ai` в `appsettings.json`; в Development `Ai:Mode=Mock`. В Production
при `Ai:Enabled=true` и `Ai:Mode=Live` обязателен `Ai:ApiKey` (только через
окружение; ключ не возвращается API и не логируется).

| Ключ | По умолчанию | Назначение / валидация |
|---|---|---|
| `Ai:Enabled` | `true` | Feature flag ИИ; `false` — детерминированный fallback без лимита и провайдера |
| `Ai:Mode` | `Live` | `Mock` или `Live` (в `appsettings.Development.json` — `Mock`) |
| `Ai:BaseUrl` | `https://api.deepseek.com/v1` | Абсолютный HTTP(S)-URL OpenAI-совместимого endpoint |
| `Ai:ApiKey` | пусто | Ключ провайдера; обязателен для `Enabled && Mode=Live` |
| `Ai:Model` | `deepseek-flash` | Имя модели для `IChatClient` |
| `Ai:TimeoutSeconds` | `30` | Таймаут запроса провайдера, > 0 |
| `Ai:DailyQuestionLimit` | `50` | Лимит вопросов на пользователя в день МСК, 1..1000 |
| `Ai:CacheTtlMinutes` | `15` | TTL кэша ответов, > 0 |
| `Ai:MaxQuestionLength` | `1000` | Максимальная длина вопроса, 1..4000 |
| `Ai:MaxToolIterations` | `4` | Максимум итераций tool loop, 1..8 |

- **Live**: `OpenAIClient` (`Microsoft.Extensions.AI.OpenAI`) с
  `Endpoint = BaseUrl + "/"`, `NetworkTimeout = TimeoutSeconds`,
  `GetChatClient(Model).AsIChatClient()`. Провайдер получает system prompt,
  tools, tool results и usage-токены в формате OpenAI Chat Completions
  (`/chat/completions`).
- **Mock**: `MockChatClient` детерминированно выбирает инструмент по ключевым
  словам вопроса (период, МП, top-N, сортировка, тип отчёта), вызывает его через
  тот же каталог и формирует ответ из `summary`; не требует ключа и сети.
  Используется в Development, unit/eval и интеграционных тестах.
- **Отзывы**: в приложении через Infrastructure регистрируется EF
  `ReviewInsightsRepository` и используются синхронизированные `reviews` WB/Ozon
  (тексты уже очищены sanitizer'ом; при отсутствии данных — `available=false`).
  `AddAi` оставляет `TryAdd`-fallback: в `Mock` — детерминированный
  `MockReviewInsightsRepository` (30 синтетических отзывов за 30 дней с
  тестовыми контактами), в `Live` — `EmptyReviewInsightsRepository`. Fallback
  используется в unit-тестах и хостах без Infrastructure; см. ADR 0011.

## API

`POST /api/v1/ai/ask` (Bearer). Запрос:

```json
{
  "question": "Почему упала выручка?",
  "context": "summary",
  "from": "2026-12-01",
  "to": "2026-12-07",
  "marketplace": "wb"
}
```

Обязателен только `question`; по умолчанию период — последние 7 дней включая
сегодня МСК, маркетплейс — все. Ответ:

```json
{
  "answer": "Выручка снизилась на …",
  "table": {
    "title": "…",
    "columns": [{ "key": "…", "label": "…", "format": "percent" }],
    "rows": [{ "…": "…" }]
  },
  "tools": ["explain_variance"],
  "usage": {
    "promptTokens": 120,
    "completionTokens": 30,
    "totalTokens": 150,
    "questionsToday": 1,
    "dailyLimit": 50
  },
  "cached": false,
  "fallback": false,
  "from": "2026-12-01",
  "to": "2026-12-07",
  "marketplace": "wb",
  "generatedAt": "2026-12-07T10:00:00Z"
}
```

Форматы колонок: `text`, `money`, `count`, `percent`, `number`, `date`.
Ошибки — `ProblemDetails`: `401` без Bearer, `400` с заголовками «Вопрос не
должен быть пустым», «Слишком длинный вопрос», «Слишком длинный контекст»,
«Некорректная дата», «Некорректный период», «Слишком большой период»,
«Неизвестный маркетплейс»; `429` — «Дневной лимит вопросов ИИ исчерпан».
Дополнительно действует общий rate limiter API (см. ADR 0008).

## Telegram-бот и недельный дайджест

- Команда `/ask <вопрос>` и любой свободный текст (не команда) идут в
  `IAiAssistant` с `Context="telegram"`, периодом последних 7 дней МСК и
  `NotifyChatId` (для `generate_report`). `/ask` без текста — подсказка с
  примером; пустой текст — список доступных команд; `/help` дополнен `/ask`.
- Ответ бота — `answer` + детерминированная таблица через `AiTextFormatter`
  (plain text, существующее разбиение длинных сообщений). Лимит и ошибки
  показываются понятными сообщениями.
- Недельный дайджест: `TelegramDigestService` после создания отчётов один раз
  вызывает `IWeeklyInsightsGenerator.GenerateWeeklyInsightsAsync` и добавляет
  к статической сводке «ИИ-комментарий». Детерминированные факты включают
  variance, рекламу, стоки, воронку и отзывы; при сбое ИИ отправляется
  fallback-текст, ошибка одного получателя не отменяет остальные. Журнал
  пишется с `user_id = null`, `context = weekly_digest`; токены учитываются.
- Команды бота вне ИИ: `/alerts` — последние срабатывания и активные правила
  алертов, `/sync` — статус и свежесть WB/Ozon, `/settings` — статус аккаунтов
  и подсказка по настройкам, `/costs` — сводка по себестоимости и подсказка
  загрузить файл в Mini App (`/costs`); `/help` обновлён. Загрузка файлов в
  боте вне объёма — webhook принимает только текст.

## Mini App

- `AiApi.ask(request)` → `POST /api/v1/ai/ask`; модели `AskAiRequest`,
  `AskAiResponse`, `AiTable`, `AiUsage` в `api.models.ts`.
- `/ai` (`AiChatPage`, lazy, signals/OnPush): приветствие и подсказки
  («Почему упала выручка?», «Топ-10 SKU по марже», «Что с OOS?», «Оцени
  рекламу»), контекст из query-параметров `context`, `from`, `to`,
  `marketplace` с бейджем «Контекст: …», поле ввода (Enter — отправить,
  Shift+Enter — новая строка), индикатор загрузки, ошибка с «Повторить»,
  история сообщений в рамках сессии, ответ с текстом, таблицей
  (`role="region"`, `caption`, `scope`, `tabular-nums`, горизонтальный скролл)
  и метаданными (`cached`/`fallback`/инструменты/осталось вопросов/период).
  Двойная отправка блокируется, запрос отменяется при destroy, устаревшие
  ответы отбрасываются по счётчику запросов.
- `AskAiButton` (`shared`) ведёт на `/ai?context=…&from=…&to=…&marketplace=…`
  с контекстом «Сводка», «Ассортимент», «Стоки и OOS», «Реклама», «Отчёты», а
  также шести новых дашбордов (`dashboards/funnel`, `dashboards/reviews`,
  `dashboards/search`, `dashboards/finance`, `dashboards/supplies`,
  `dashboards/prices`) и кнопки из «Отчётов».
- Нижняя навигация: 5 вкладок «Сводка / Дашборды / Отчёты / Настройки / ИИ»
  (сетка 5 колонок, компактные подписи на 375px). `BackButton` скрыт только
  на корневых `/summary` и `/dashboards`, а на остальных экранах (включая
  `/ai`) возвращает на предыдущий экран по стеку навигации; `start_param=ai`
  открывает `/ai`.
- Скачивание XLSX в «Отчётах» использует `Telegram.WebApp.openLink`, а при
  недоступности/блокировке — явную ошибку и ссылку для ручного открытия;
  `AuthService` не сбрасывает свежую сессию при запоздавшем 401 старого
  токена.
- Стили чата и кнопки вынесены в глобальный `web/src/styles.scss` (бюджет
  компонентных стилей); используются переменные темы Telegram, тёмная/светлая
  темы, focus-visible и touch-target ≥ 44px.

## Eval и тесты

- Набор `backend/tests/MpAnalytics.UnitTests/Ai/Eval/ai-eval-set.json` — 28
  русскоязычных вопросов по всем инструментам (KPI, продажи, остатки, реклама,
  variance, отзывы, воронка, отчёты всех 10 типов), включая период,
  маркетплейс, top-N, сортировку и контекст.
- `AiEvalTests` прогоняет вопросы через `AiAssistant` с `MockChatClient`:
  сверяет таблицу/сводку с детерминированным выполнением инструмента и
  дополнительно сравнивает нормализованные числа текста и таблицы с
  независимо зафиксированным golden-полем `expectedNumbers` каждого вопроса
  (`generate_report`: GUID нормализуются, колонка `id` игнорируется).
  Требование — точное совпадение golden-чисел (28/28).
- Integration-тесты (`AiEndpointsTests`, `AiPersistenceTests`,
  `WeeklyDigestIntegrationTests`, `TelegramAiBotTests`) проверяют 401/400/429,
  атомарный лимит, кэш, журнал/токены, fallback при сбое провайдера и
  disabled-режим, реальные данные воронки/отзывов после синхронизации WB/Ozon,
  а также WireMock-контракт DeepSeek: endpoint, `Authorization`, system prompt,
  tools, tool-сообщение и usage-токены.
- Unit-тесты `AiServiceCollectionExtensionsTests` проверяют `TryAdd`-fallback
  репозитория отзывов, `AiEvalTests` — eval-набор; frontend: Vitest-спеки
  `AiApi`, `AskAiButton`, `AiChatPage`, `Shell` и страниц с кнопкой «Спросить
  ИИ».

```bash
dotnet test backend/tests/MpAnalytics.UnitTests/MpAnalytics.UnitTests.csproj -c Release --filter FullyQualifiedName~Ai
dotnet test backend/tests/MpAnalytics.IntegrationTests/MpAnalytics.IntegrationTests.csproj -c Release --filter FullyQualifiedName~Ai
cd web && npm run lint && npm run format:check && npm test -- --watch=false && npm run build
```

## Ограничения

- Live-контракт DeepSeek (OpenAI-совместимый `/chat/completions`, tool calling,
  usage) зафиксирован WireMock-тестами; реальный ключ DeepSeek в спринте 6 не
  проверялся. В Development/CI используется детерминированный `MockChatClient`.
- Eval проверяет выбор инструмента и точность чисел относительно
  golden-набора и детерминированного слоя (ADR 0014); семантическое качество
  формулировок live-модели — предмет последующего eval на реальном провайдере.
- Кэш ответов — in-memory на инстанс API (не распределённый); дневной лимит и
  токены хранятся в PostgreSQL и атомарны.
- `get_funnel` и `get_reviews_summary` используют синхронизированные данные
  (`funnel_daily` и `reviews`) и возвращают `available=false`, если за период
  нет данных; в Development mock-синхронизация WB/Ozon наполняет оба источника.
  `MockReviewInsightsRepository` в API не используется (EF-репозиторий
  приоритетнее) и остаётся fallback'ом для тестов/хостов без Infrastructure.
- Потоковый ответ (streaming) и вызов нескольких инструментов параллельно не
  реализованы: tool loop последовательный, до `MaxToolIterations`.
- UI allowlist/расписаний/порогов/лимитов ИИ и шаблонов — после появления API
  настроек; экраны показывают текущие лимиты/статусы без фиктивных контролов.
