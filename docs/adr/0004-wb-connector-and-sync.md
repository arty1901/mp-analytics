# ADR 0004 — Коннектор Wildberries, синхронизация и mock-режим

- Статус: Принято
- Дата: 2026-12-27

## Контекст

Спринт 1 (FR-2.1–2.3, FR-4.1–4.4) добавляет коннектор Wildberries: хранение
токена в зашифрованном виде, синхронизацию каталога, цен, остатков, заказов и
продаж, журнал `sync_runs`, raw-слой и mock-режим для разработки без реальных
токенов. На старте спринта реального токена WB нет, поэтому основной
демонстрационный путь — детерминированный mock за 30 дней.

## Решение

### Шифрование секретов at rest

- Токен WB (JSON `{"token":"..."}`) шифруется AES-256-GCM (`AesGcm`) со
  случайным 12-байтным nonce и 16-байтным тегом; AAD привязан к версии формата.
  Формат значения: `v1.<base64(nonce|tag|ciphertext)>`; так можно сменить
  алгоритм без миграции схемы.
- Ключ — `Security:TokenEncryptionKey` (base64, ровно 32 байта). В Production
  обязателен и задаётся только через окружение; в Development допустим явный
  placeholder-ключ в `appsettings.Development.json`. Невалидный/короткий ключ
  останавливает запуск (валидация опций на старте).
- Шифрование инкапсулировано за `ISecretProtector` (Core), реализация —
  `AesGcmSecretProtector` (Infrastructure). Расшифровка tamper/чужого ключа
  возвращает `false` без исключения; синхронизация при этом помечает запуск
  `failed` с сообщением «WB credentials cannot be decrypted.».
- Токен не возвращается API (`GET /api/v1/settings/wb/token` отдаёт только
  `configured`, `isActive`, `updatedAt`) и не логируется. Перед сохранением
  токен проверяется `GET /ping`; отклонённый токен не затирает существующий.
  Удаление токена очищает креды и деактивирует аккаунт.

### Коннектор и mock-режим

- Абстракция `IWbClient` в `MpAnalytics.Core.Wb`. Выбор реализации — по
  `Integrations:Wb:Mode` (`Mock` в Development, `Live` по умолчанию в базовом
  конфиге). Размеры страниц и rate-limit'ы — в `Integrations:Wb`.
- `LiveWbClient`: заголовок `Authorization: <token>` без `Bearer`; хосты
  `content-api`, `discounts-prices-api`, `statistics-api`, `common-api`;
  методы `POST /content/v2/get/cards/list`, `GET /api/v2/list/goods/filter`,
  `GET /api/v1/supplier/{stocks,orders,sales}?dateFrom=...` и `GET /ping`.
  Пагинация: карточки — курсор `updatedAt`/`nmID`, цены — `offset`/`limit`.
  Повторы с экспоненциальной задержкой на 429/5xx/сетевые ошибки/таймауты;
  `Retry-After` учитывается; 401/403/400 не ретраятся. Rate limiting — по
  методам (cards/prices/stocks/orders/sales, отдельные лимиты в минуту).
  Ошибки — `WbApiException` со статусом и сообщением без токена; сырой JSON
  ответа возвращается в моделях страниц для raw-слоя.
- `MockWbClient` детерминирован относительно `TimeProvider`: 12 товаров,
  3 склада, 30-дневная история заказов/продаж с отменами и возвратами
  (`R...`, `isStorno`), нулевые остатки, пагинация и фильтрация по
  `lastChangeDate >= dateFrom` (как у WB statistics API). Повторный вызов при
  том же времени даёт тот же результат.

### Модель данных

- Миграция `AddWbIntegration`: `accounts`, `products`, `prices_snapshot`,
  `stocks_snapshot`, `orders`, `order_items`, `sales`, `sync_runs`,
  `raw_payloads`. Все таблицы фактов привязаны к `account_id` (задел под
  несколько кабинетов/Маркетплейсов, NFR-9).
- Естественные ключи upsert'а: товары — `(account_id, marketplace,
  external_id)`; заказы — `(account_id, external_id = gNumber)`; позиции —
  `(account_id, external_id = srid)` и `(order_id, external_id)`; продажи —
  `(account_id, external_id = saleID)`; снимки цен — `(product_id,
  captured_at)`; снимки остатков — `(product_id, warehouse_name, captured_at)`.
  Снимки пишутся с `captured_at = sync_runs.started_at` (микросекундная
  точность), поэтому повторный запуск создаёт новый снимок, а не дублирует
  текущий.
- Заголовок заказа пересчитывается из позиций (`ordered_at` = минимум,
  `last_change_at` = максимум, `total_price` = сумма). `products` в спринте 1
  хранит нормализованные карточки маркетплейса; единый SKU-каталог и
  `product_links` появятся в спринте 2 (FR-5) и будут ссылаться на эти записи.

### Синхронизация и raw-слой

- `WbSyncRunner` (Infrastructure): старт (`TryStartAsync`), выполнение
  (`ExecuteAsync`), `RunNowAsync` для Quartz. Типы запуска: `full` (карточки →
  цены → остатки → заказы → продажи) и `orders_stocks` (остатки → заказы →
  продажи).
- Окно заказов/продаж: первый запуск — `now - Sync:InitialBackfillDays`
  (30 дней); последующие — `max(finished_at успешных запусков) -
  Sync:OverlapMinutes` (10 минут), с ограничением не раньше окна backfill и не
  позже `now`. Так первый запуск наполняет БД данными за 30 дней, а
  последующие добирают изменения по `lastChangeDate`.
- Защита от параллельных запусков — уникальный частичный индекс
  `ux_sync_runs_running_account` на `(account_id) WHERE status = 'running'`;
  второй старт получает `AlreadyRunning` (API → 409 с `runId` активного
  запуска, Quartz-задача — пропуск). При старте в Development «зависшие»
  `running`-запуски помечаются `failed` (`FailAbandonedAsync`). Ошибка стадии
  помечает запуск `failed`, сохраняет счётчики завершённых стадий и сообщение
  без секретов; данные предыдущих стадий уже зафиксированы.
- Ручной запуск: `POST /api/v1/sync` создаёт запись и ставит id в
  in-memory канал (`SyncRunDispatcher`), фоновый `SyncBackgroundWorker`
  выполняет запуск в отдельном scope и отвечает 202. Статус:
  `GET /api/v1/sync/status` отдаёт аккаунт без секретов, активный/последний
  запуск, последние успешные по типам, последние 10 запусков и свежесть данных
  (max `updated_at`/`captured_at` по таблицам).
- Каждый ответ/страница API пишется в `raw_payloads` (`jsonb`) с endpoint
  (`wb.cards`, `wb.prices`, `wb.stocks`, `wb.orders`, `wb.sales`), ключом
  запроса (курсор/offset/dateFrom), `sync_run_id` и
  `expires_at = fetched_at + Sync:RawRetentionDays` (90 дней).
- В Development при `Dev:SeedMockWbAccount=true` и mock-режиме создаётся
  дефолтный WB-аккаунт с mock-токеном (через `WbTokenService`), если креды не
  заданы. `scripts/seed-demo.sh` выполняет dev-auth → `POST /api/v1/sync` →
  ожидание статуса.

### Расписание (Quartz.NET 3.x)

- `WbFullSyncJob` — ежедневно 03:00 МСК (`Sync:Scheduling:FullSyncCron`),
  `WbOrdersStocksSyncJob` — каждые 30 минут 09:00–21:00 МСК
  (`OrdersStocksCron`), `RawPayloadCleanupJob` — удаление просроченных
  `raw_payloads` в 03:30 МСК (`RawCleanupCron`); часовой пояс —
  `Sync:Scheduling:TimeZone` (`Europe/Moscow`).
- Запуск планировщика вынесен в `SyncSchedulerHostedService`, который читает
  `IOptions<SyncOptions>` на старте хоста: `Sync:Scheduling:Enabled=false`
  полностью отключает Quartz (используется в тестах и позволяет выключить
  расписание без удаления кода). Cron-выражения и таймзона валидируются при
  старте; в тестах проверяется время срабатывания в МСК.
- Расписание использует in-memory job store Quartz; при нескольких инстансах
  API потребуется кластерный job store или внешняя блокировка (сейчас запуск
  один).

## Последствия

- Реальный токен WB ещё не проверялся: при его появлении нужно сверить
  эндпоинты/форматы ответов WB, лимиты по методам и окно `dateFrom` для
  остатков; контрактные тесты на WireMock уже фиксируют ожидаемые форматы.
- `GET /api/v1/settings/wb/token` и `POST /api/v1/sync` доступны любому
  пользователю allowlist (ролей нет); UI настроек и синхронизации — спринт 4.
- Отдельная таблица `audit_log` не вводилась: события токена и синхронизации
  пишутся структурированными логами без секретов.
- `raw_payloads` растёт с каждым запуском; очистка по TTL выполняется
  Quartz-задачей. Повторная обработка raw-слоя в отдельный сервис не выделена.
- `products` пока не объединяет WB и Ozon; сопоставление SKU и COGS — спринт 2.
- Воронка, реклама, финансы, отзывы, возвраты, поставки и тарифы WB в спринт 1
  не входят.
