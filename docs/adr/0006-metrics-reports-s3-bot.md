# ADR 0006 — Семантический слой метрик, XLSX-отчёты в S3 и Telegram-бот

- Статус: Принято
- Дата: 2026-12-27
- Опирается на: ADR 0002, ADR 0003, ADR 0004, ADR 0005

## Контекст

Спринт 3 добавляет поверх данных WB и Ozon из спринтов 1–2 детерминированный
слой бизнес-метрик и P&L-сводку за период, асинхронные XLSX-отчёты в
S3-совместимом хранилище с presigned-ссылками и историей, а также
Telegram-бота с вебхуком и командами `/start`, `/summary`, `/report` (отчёт
приходит файлом в чат). Результат спринта — «отчёт в чате по команде».
Финансовые отчёты и реклама маркетплейсов ещё не синхронизированы, поэтому
P&L не должен содержать выдуманных чисел. Реальный токен Telegram на старте
спринта не проверялся: контракт Bot API зафиксирован WireMock-тестами.

## Решение

### Семантический слой метрик и МСК-периоды

- Периоды задаются включительными датами `from`/`to` в МСК (фиксированный
  UTC+3, `MoscowTime`); день заказа/продажи определяется переводом UTC-времени
  (`ordered_at`, `sold_at`) в МСК. По умолчанию — последние 30 дней включая
  сегодняшний день МСК, максимум — 366 дней; предыдущий период для сравнения —
  столько же дней непосредственно перед `from`. Деньги — RUB, округление до 2
  знаков `AwayFromZero`, проценты — до 2 знаков.
- В заказах и продажах хранится количество единиц: миграция `AddLineQuantities`
  добавляет `order_items.quantity` (`> 0`) и `sales.quantity` (ненулевое;
  сторно-строки WB отрицательные, сторно уменьшает GMV, COGS и количество);
  WB-строки синхронизируются с `quantity = 1` (сторно `-1`), Ozon — с
  `quantity` из отправления. `units_ordered`/`units_bought` считаются по
  количеству, а не по числу строк.
- `MetricRegistry` (Core) — единый реестр метрик: код, название, формула,
  доступность (`available`), примечание. Реестр отдаётся `GET /api/v1/metrics`
  и документируется в [docs/metrics.md](../metrics.md).
- Агрегация — в Core: `SummaryMetricsCalculator` (чистая функция) считает
  сводку по минимальным проекциям фактов (`MetricsFacts`), которые
  `MetricsRepository` (Infrastructure, EF Core) выбирает одним запросом за
  объединённое окно «предыдущий + текущий период» без EF/HTTP в Core.
  `SummaryMetricsService` валидирует период и вызывает калькулятор; COGS
  берётся по версии `cost_history` с максимальной `effective_from <= дата
  продажи (МСК)` и `total_unit_cost = cost + packaging_cost + other_costs`.
- `GET /api/v1/dashboard/summary?from=&to=&marketplace=` (Bearer) отдаёт
  текущий/предыдущий `PnlMetrics`, разбивку по маркетплейсам, дням, SKU и
  категориям, а также список недоступных метрик; событие 2080. Ошибки
  валидации — `ProblemDetails` 400 («Некорректная дата», «Некорректный
  период», «Слишком большой период», «Неизвестный маркетплейс»).
- В Development при `Dev:SeedMockCosts=true` создаются mock-версии COGS для 14
  SKU mock-каталога (упаковка 45 ₽, прочие 25 ₽, `effective_from` — 60 дней
  назад), чтобы демо-сводка и отчёты были непустыми (событие 2033).

### P&L без выдуманных финансов

- Доступны 13 метрик (`gmv_ordered`, `gmv_bought`, `orders`, `buyouts`,
  `cancellations`, `returns`, `units_ordered`, `units_bought`,
  `average_check`, `cogs`, `gross_profit`, `gross_margin_percent`,
  `units_without_cost`). Валовая прибыль — `gmv_bought − cogs` до комиссии,
  логистики, рекламы и прочих удержаний; при `gmv_bought <= 0`
  маржинальность — `null`.
- Метрики, требующие финансов/рекламы (`commission`, `logistics`, `storage`,
  `acquiring`, `ads`, `drr`, `roas`, `net_revenue`, `contribution_margin`),
  присутствуют в реестре и ответе сводки с `available = false` и примечанием
  «нет данных: финансы и реклама маркетплейсов не синхронизированы»; они не
  вычисляются из предположений до синхронизации финансов (спринты 5/7).
- Неполная себестоимость не скрывается: единицы без версии `cost_history`
  считаются в `units_without_cost` и `cogs_complete = false`; в P&L, боте и
  XLSX выводится предупреждение о неполной COGS.

### S3-хранилище

- Абстракция `IFileStorage` (Core) с методами `EnsureBucketAsync`, `PutAsync`,
  `GetAsync`, `DeleteAsync`, `GetPresignedDownloadUrl` и
  `SetPrefixExpirationAsync`; реализация `S3FileStorage` (Infrastructure) на
  `AWSSDK.S3` с `ForcePathStyle` и configurable `Storage:Endpoint`,
  `Storage:Bucket`, `Storage:AccessKey`, `Storage:SecretKey`, `Storage:Region`.
  Ключи в Production обязательны (валидация опций при старте), в Development
  подставляются локальные значения Silo.
- `EnsureBucketAsync` идемпотентна (`BucketAlreadyOwnedByYou` /
  `BucketAlreadyExists` / `Conflict` считаются успехом). При старте в
  Development создаётся бакет (событие 2034) и lifecycle-правило `reports/` на
  `Reports:RetentionDays` (30 дней; ошибка lifecycle логируется предупреждением
  2035 и не валит старт). Presigned GET-ссылки строятся от `Storage:Endpoint`
  (HTTP/HTTPS) с TTL из настроек. Любая ошибка S3 оборачивается в
  `StorageException` с безопасным сообщением без секретов.
- Локальный стенд и интеграционные тесты используют Silo (ADR 0002);
  Testcontainers-`ApiFactory` поднимает контейнер Silo рядом с PostgreSQL 17.

### XLSX-отчёты

- `ReportDocument` (Core) — период, маркетплейс, время формирования и
  `SummaryMetricsResult`; `IReportExporter` (Core) реализует
  `XlsxReportExporter` (Infrastructure, ClosedXML 0.105.1).
- Книга содержит листы «Сводка» (период, маркетплейс, время МСК, показатели
  текущего и предыдущего периодов, разбивка по маркетплейсам и примечание о
  несинхронизированных финансах), «По SKU», «По дням», «По категориям» с
  числовыми форматами денег/процентов/дат. XLSX генерируется детерминированно
  из сводки — без пересчёта метрик в UI/боте.

### Асинхронные отчёты, история и API

- Миграция `AddReportJobs`: таблица `report_jobs` (`id`, `type`, `marketplace`,
  `period_from`, `period_to`, `status`, `object_key`, `file_name`,
  `size_bytes`, `error`, `requested_by`, `notify_chat_id`, `created_at`,
  `started_at`, `completed_at`, `expires_at`, `delivered_at`,
  `delivery_error`; индексы по `created_at` и `(status, expires_at)`).
  Статусы: `queued`, `running`, `succeeded`, `failed`, `expired`; переходы
  проверяются методами `ReportJob`.
- `ReportService` создаёт job (`type = summary`, период ≤ `Reports:MaxPeriodDays`,
  проверка `from <= to`) и ставит его в очередь `IReportJobEnqueuer` (в Api —
  in-memory `Channel` `ReportJobDispatcher`, читает `ReportBackgroundWorker` в
  отдельном scope). `ReportProcessor` (Core) формирует сводку, XLSX, кладёт
  объект в S3 по ключу `reports/{yyyy}/{MM}/{id}.xlsx`, имя файла —
  `report-summary-{from}_{to}[-wb|-ozon].xlsx`, выставляет `expires_at = now +
  Reports:RetentionDays`. Ошибки генерации переводят job в `failed` с
  безопасным сообщением (события 2091–2093).
- `GET/POST /api/v1/reports` (Bearer): `POST /` → 202 + `Location`, `GET /` —
  последние 50 (лимит 1..200), `GET /{id}` — статус и `downloadUrl` (presigned
  GET, TTL `Reports:DownloadUrlTtlHours` = 24 ч, только для `succeeded` и
  неистёкших). Ошибки запроса — `ProblemDetails` 400/404; событие 2090.
- `ReportCleanupService` находит истёкшие `succeeded`-job'ы, удаляет объект из
  S3, переводит в `expired` и очищает `object_key` (ошибки по одному job'у не
  прерывают очистку). При старте Development «зависшие» `queued`/`running`
  job'ы помечаются `failed` (`Приложение перезапущено до формирования отчёта.`,
  событие 2095).
- Фоновая очередь и Quartz in-memory — один инстанс API; при нескольких
  репликах потребуется внешняя очередь (вне спринта).

### Telegram-бот, вебхук и доставка

- `TelegramOptions` расширены: `WebhookSecret` (в Production обязателен,
  валидируется при старте; в Development — явно фиктивный placeholder) и
  `ApiBaseUrl` (опциональный override Bot API для WireMock/локального мока).
- `POST /telegram/webhook` (AllowAnonymous): заголовок
  `X-Telegram-Bot-Api-Secret-Token` сравнивается constant-time по SHA-256 с
  `WebhookSecret`; неверный/отсутствующий секрет → 401 «Неверный секрет
  вебхука» без логирования присланного значения (событие 2115). Невалидный
  JSON → 400 «Некорректный JSON». Обновления без `message.from.id` и
  `message.chat.id` (например `callback_query`) → 200 и игнорируются. Валидное
  сообщение кладётся в in-memory канал (`TelegramUpdateDispatcher`, событие
  2110 без текста/ids) и обрабатывается `TelegramUpdateWorker` в scope.
- `TelegramBotService` (Core): пользователь ищется по
  `allowed_users.telegram_user_id` и активности; не найден/неактивен →
  `Unauthorized` без ответа (событие 2112). Команда берётся из первого слова с
  отбрасыванием `@bot`. Команды: `/start`, `/help` — приветствие и список
  команд; `/summary [дней]` — сводка через `SummaryMetricsService` за период,
  заканчивающийся сегодняшним днём МСК (по умолчанию 7 дней, 1..90), текст —
  `SummaryTextFormatter` (период, GMV заказанный/выкупленный с динамикой к
  предыдущему периоду, заказы/выкупы/отмены/возвраты, средний чек, COGS,
  валовая прибыль и маржа, строки WB/Ozon, предупреждение о неполной COGS,
  примечание об отсутствии финансов); `/report [дней]` — создаёт `ReportJob`
  (`type = summary`, `requestedBy = allowedUser.Id`,
  `notifyChatId = update.ChatId`, по умолчанию 30 дней, 1..90) и отвечает
  подтверждением; неизвестная команда/свободный текст — подсказка.
- `ITelegramMessenger` (Core) реализует `TelegramBotMessenger` (Infrastructure)
  на `Telegram.Bot` 22.x: `TelegramBotClientOptions(botToken, baseUrl)`,
  `SendMessage` чанками не длиннее 4096 (`TelegramMessageSplitter` режет по
  абзацам, строкам, пробелам, затем жёстко; пустых чанков нет) и
  `SendDocument` через `InputFile.FromStream`. До 3 попыток с задержкой на
  429/5xx/сетевые ошибки/таймауты (без ретрая на 400/401/403); любые
  исключения заменяются `TelegramApiException` с безопасным сообщением и
  `int? StatusCode`, без внутреннего исключения и URL токена.
- `ReportDeliveryService` (Core): только для `succeeded` с `notify_chat_id`;
  файл ≤ `Reports:BotMaxFileBytes` (20 МиБ) отправляется документом с caption
  периода и фиксирует `delivered_at` (событие 2096); при ошибке `sendDocument`
  или превышении размера отправляется presigned-ссылка (TTL `DownloadUrlTtlHours`,
  событие 2097); если не удалось и это — `delivery_error` безопасным сообщением
  (событие 2098). Логи бота (2110–2115, 2096–2098) не содержат токен, секрет
  вебхука, текст сообщения, `chat_id` и `telegram_user_id` (логируется только
  внутренний `allowed_users.id` и имя команды).

### Расписание

- Quartz-планировщик (`SyncSchedulerHostedService`) планирует 8 задач: 5
  существующих синхронизаций/очистки raw + `daily-digest`, `weekly-report`,
  `report-cleanup`. Cron'ы новых задач — в `Reports:Scheduling`
  (`DailyDigestCron` по умолчанию `0 0 9 * * ?` — ежедневно 09:00,
  `WeeklyReportCron` `0 0 9 ? * 2` — понедельник 09:00, `ReportCleanupCron`
  `0 45 3 * * ?` — ежедневно 03:45); часовой пояс — `Sync:Scheduling:TimeZone`
  (`Europe/Moscow`). `Sync:Scheduling:Enabled=false` отключает все 8 задач.
  Cron'ы валидируются при старте (`SyncScheduling.Validate` и
  `ReportsScheduling.Validate`), невалидный cron → `InvalidOperationException`.
- `TelegramDigestService` (Core): `SendDailyDigestAsync` считает сводку один
  раз за предыдущий день МСК и рассылает «Дайджест за дд.мм.гггг» + текст
  сводки каждому активному получателю с привязанным `telegram_user_id`; ошибка
  `TelegramApiException` одному получателю не прерывает остальных; возвращает
  число успешных отправок. `ScheduleWeeklyReportsAsync` за прошлую полную
  неделю (понедельник–воскресенье МСК) создаёт через `ReportService` по job'у
  на получателя (`requestedBy = allowedUser.Id`, `notifyChatId =
  telegram_user_id`); ошибка по одному получателю пропускает только его.
  События Quartz-задач: 2120 «Daily digest finished: sent={Sent}», 2121
  «Weekly reports queued: count={Count}», 2122 «Report cleanup finished:
  expired={Expired}, failed={Failed}».

## Последствия

- P&L и отчёты в спринте 3 — это маржинальная прибыль «GMV выкупленный −
  COGS» без комиссии, логистики, хранения, эквайринга и рекламы; после
  синхронизации финансов (спринты 5/7) недоступные метрики будут включены в
  тот же реестр и калькулятор, а не пересчитаны в UI.
- Отчёты пока только типа `summary`; нет UI Mini App, импорта себестоимости
  XLSX/1С и ручного ввода COGS — в Development себестоимость засевается mock'ом
  (`Dev:SeedMockCosts`).
- In-memory очередь отчётов, in-memory Quartz job store и in-memory канал
  обновлений бота рассчитаны на один инстанс API; при горизонтальном
  масштабировании потребуется внешняя очередь и persistent job store.
  «Зависшие» отчёты после рестарта помечаются `failed`, автоматического
  перезапуска нет.
- Вебхук Telegram регистрируется вручную/при деплое (`setWebhook` с
  `secret_token`); публичного туннеля и автоматической регистрации в спринте
  нет. Реальный Bot API не проверялся — контракт зафиксирован WireMock;
  `Telegram:ApiBaseUrl` позволяет локальный mock без выхода в интернет.
- S3-хранилище — один бакет, без IAM-ролей, мультибакетности и CDN; очистка
  объектов выполняется lifecycle-правилом `reports/` и задачей
  `report-cleanup`.
- Доступ к API отчётов/сводки — по JWT любого пользователя allowlist (ролей
  нет); бот — только для активных записей `allowed_users` с привязанным
  `telegram_user_id`. Отдельного `audit_log` нет — события пишутся в
  структурированные логи без секретов и персональных данных.
