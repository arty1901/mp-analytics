# MP Analytics — спецификация проекта

| | |
|---|---|
| Версия | 1.3 |
| Дата | 2026-12-28 |
| Статус | v1.0 реализована; передача |
| Репозиторий | `mp-analytics` (монорепо) |
| Бот | @vladawbbot (один на WB и Ozon) |
| Хостинг | локальная разработка; прод — РФ, 1 VM, Docker Compose + Caddy |

Документ — единый источник правды (Source of Truth) по ФТ, требованиям, архитектуре, подходам и плану. При изменениях — обновлять документ и фиксировать значимые решения в `docs/adr/`.

---

## 1. Общие сведения

### 1.1. Назначение
Telegram-бот + Telegram Mini App для аналитики продавца на Wildberries и Ozon: дашборды, отчёты XLSX, алерты, ИИ-аналитика. Бэкенд — .NET 10, данные — PostgreSQL, файлы — S3-совместимое хранилище.

### 1.2. Цели v1.0
- Единая витрина показателей WB + Ozon.
- Автоматическая регулярная отчётность (XLSX, дайджесты).
- Контроль отклонений (алерты).
- Быстрые ответы на вопросы по данным через ИИ (числа считает детерминированный слой, LLM только интерпретирует).

### 1.3. Вне объёма v1.0
- Ролевая модель (RBAC).
- Несколько продавцов/юрлиц (мультитенантность).
- Работа вне Telegram.
- Экспорт сырых данных (будет отдельно).
- Прямая интеграция с 1С по API (этап 1 — файловый обмен; HTTP/OData — позже).
- Нативные мобильные приложения.

### 1.4. Ограничения
- 1 пользователь (задел до 10), 1 продавец, 1 магазин.
- Оба маркетплейса.
- Локальная разработка; сервер/домен появятся позже (хостинг РФ).
- Токены WB/Ozon и файл себестоимости появятся позже — предусмотреть mock-режим.

---

## 2. Зафиксированные решения

| Область | Решение |
|---|---|
| Пользователи | 1 (до 10), без ролей; доступ по allowlist: `username` + привязка к `user.id` при первом входе |
| Магазин | 1 продавец, 1 магазин; WB + Ozon |
| Язык/локаль | ru-RU, МСК, RUB, даты `дд.мм.гггг` |
| Клиент | Telegram-бот @vladawbbot (чат) + Telegram Mini App, запуск через меню-кнопку; вне Telegram не работает |
| Mini App | Angular 22: standalone, signals, Angular Material, Chart.js, hash-роутинг |
| Авторизация | Валидация `initData` (HMAC-SHA256 по бот-токену), `auth_date` ≤ 24 ч, JWT 1 ч в памяти, re-auth по 401; dev-auth только в Development |
| Backend | .NET 10 LTS, модульный монолит, Minimal API, EF Core 10 |
| БД | PostgreSQL |
| Файлы | S3-совместимое хранилище (локально Silo, см. ADR 0002); отчёты XLSX |
| Фоновые задачи | Quartz.NET |
| ИИ | DeepSeek (OpenAI-совместимый API) через `Microsoft.Extensions.AI`; tool calling; только агрегаты без ПДн |
| Отчёты | XLSX, только агрегаты; сырые выгрузки — отдельно |
| Себестоимость | 1С (файл) + Excel + ручной ввод; после MVP |
| Хостинг | Локально сейчас; прод — РФ, 1 VM, Docker Compose + Caddy |
| Процесс | 1 разработчик + AI-агенты; спринты 2 недели; жёстких дат нет |

---

## 3. Функциональные требования

### FR-1. Доступ и пользователи
- **FR-1.1.** Allowlist: нормализованный `username` (без `@`, lower-case) + `telegram_user_id` (заполняется при первом входе).
- **FR-1.2.** Первый вход: если username есть в allowlist и ID не привязан — привязать ID и пустить. Далее доступ только по привязанному ID; при несовпадении — отказ (защита от перехвата username).
- **FR-1.3.** Ролевой модели нет: все допущенные пользователи имеют полный доступ.
- **FR-1.4.** Авторизация Mini App: Angular передаёт сырой `Telegram.WebApp.initData` в `POST /api/v1/auth/telegram`; бэкенд проверяет подпись, `auth_date` (24 ч), allowlist → выдаёт JWT (1 ч). JWT хранится в памяти, при 401 — тихая переавторизация по `initData`.
- **FR-1.5.** Чат: доступ только пользователям из allowlist (по `from.id` после привязки).
- **FR-1.6.** Вне Telegram: в Production показывать заглушку «Откройте приложение через Telegram»; в Development автоматически открывать полный интерфейс и входить через `/api/v1/auth/dev` без проверки Telegram `initData`/allowlist (эндпоинт в Production не регистрируется).
- **FR-1.7.** Журнал входов и действий (аудит).

**AC:** валидный `initData` → JWT; поддельный/просроченный → 401; пользователь не из allowlist → 403; вне Telegram в Production → заглушка; вне Telegram в Development → полный интерфейс и dev-вход.

### FR-2. Интеграция Wildberries
- **FR-2.1.** Хранение WB-токена в зашифрованном виде, проверка валидности, замена/удаление.
- **FR-2.2.** Синхронизация: карточки, цены/скидки, остатки, заказы и продажи, воронка, реклама, финансы, отзывы/вопросы, возвраты, поставки, тарифы.
- **FR-2.3.** Rate limiting по методам, retry/backoff, пагинация, идемпотентные upsert, журнал `sync_runs`.

### FR-3. Интеграция Ozon
- **FR-3.1.** Хранение `Client-Id` + `Api-Key` (Seller) и ключа Performance (реклама, опционально); проверка валидности.
- **FR-3.2.** Синхронизация: каталог, цены, остатки, отправления FBO/FBS, аналитика (с учётом Premium), отзывы/вопросы, возвраты, финансы/транзакции, отчёты, поставки, цены конкурентов.
- **FR-3.3.** Feature flags для Premium/бета-методов: без подписки часть блоков скрыта, остальное работает.

### FR-4. Синхронизация (общая)
- **FR-4.1.** Расписание: полная синхронизация раз в сутки; заказы/остатки — каждые 30 мин в рабочие часы; ручной запуск из бота/Mini App.
- **FR-4.2.** Защита от параллельных запусков, журнал `sync_runs` (статус, длительность, ошибки), метрика свежести данных.
- **FR-4.3.** Raw-слой: сырые ответы API сохраняются для повторной обработки (retention 90 дней).
- **FR-4.4.** Mock-режим: коннекторы за интерфейсами `IWbClient`/`IOzonClient`, фикстуры для локальной разработки, переключение конфигом.

### FR-5. Каталог и сопоставление SKU
- **FR-5.1.** Внутренний SKU и привязки: WB (`nmId`, `vendorCode`, баркод), Ozon (`sku`, `offer_id`), 1С.
- **FR-5.2.** Автосопоставление по артикулу/баркоду, ручное подтверждение/разъединение в Mini App, отчёт «несопоставленные товары».
- **FR-5.3.** История изменений привязок.

### FR-6. Себестоимость и затраты (после MVP)
- **FR-6.1.** Импорт XLSX по шаблону: SKU, себестоимость, упаковка, прочие затраты, дата начала действия.
- **FR-6.2.** Ручной ввод/редактирование в Mini App.
- **FR-6.3.** 1С: этап 1 — файл Excel/CSV; этап 2 — HTTP-сервис/OData.
- **FR-6.4.** История себестоимости, валидация, журнал загрузок, отчёт об ошибках.
- До появления COGS: юнит-экономика считается без себестоимости с пометкой «нет данных»; в dev — синтетические значения.

### FR-7. Метрики и аналитический слой
- **FR-7.1.** Реестр метрик: код, название, формула, источник, гранулярность (`docs/metrics.md`).
- **FR-7.2.** Базовые: GMV заказанный/выкупленный, units, заказы, выкупы, отмены, возвраты, средний чек, комиссия, логистика, хранение, эквайринг, реклама, ДРР, ROAS, net revenue, маржа, маржинальность.
- **FR-7.3.** Воронка: просмотры → корзина → заказ → выкуп, конверсии шагов.
- **FR-7.4.** Ассортимент: ABC (выручка/маржа), XYZ, dead stock, новинки.
- **FR-7.5.** Стоки: остатки по складам, days of cover, OOS-дни, оценка упущенных продаж, оборачиваемость.
- **FR-7.6.** Реклама: расходы, показы, клики, CTR, CPC, заказы, ДРР, ROAS по кампаниям и SKU.
- **FR-7.7.** Отзывы: рейтинг, динамика, тональность, темы, скорость ответа.
- **FR-7.8.** Поиск: запросы, позиции, доля заказов, конверсия.
- **FR-7.9.** Финансы: сверка заказов ↔ реализации ↔ транзакций, удержания, штрафы.
- **FR-7.10.** Периоды: день/неделя/месяц/произвольный; сравнение с предыдущим периодом и прошлым годом (при наличии истории).

### FR-8. Дашборды (10)
1. Сводка (P&L и динамика)
2. Воронка и конверсии
3. Ассортимент (ABC/XYZ, новинки, dead stock)
4. Стоки и OOS (по складам)
5. Реклама (ДРР/ROAS, кампании, кластеры)
6. Отзывы и вопросы
7. Поисковые запросы и позиции
8. Финансы и сверка
9. Поставки и приёмка
10. Цены и конкуренты (Ozon)

Каждый: фильтры (период, МП, категория, SKU, склад), графики, таблицы, drill-down до SKU, экспорт XLSX.

**AC:** расхождение с отчётами кабинета ≤ 0,5% на контрольных выборках.

### FR-9. Отчёты и выгрузки
- **FR-9.1.** Генератор XLSX (ClosedXML): листы summary / по SKU / по дням / по категориям; только агрегаты.
- **FR-9.2.** Асинхронная генерация, S3, presigned URL (TTL по умолчанию 1 ч, `Reports:DownloadUrlTtlHours`; сокращено с 24 ч в ADR 0015), хранение 30 дней, lifecycle-политика.
- **FR-9.3.** Доставка: файлом в чат (≤ 20 МБ) или ссылкой; скачивание из Mini App; история отчётов.
- **FR-9.4.** Отчёты по расписанию: ежедневный дайджест 09:00 МСК; недельный — понедельник 09:00 МСК (настраивается).
- **FR-9.5.** Экспорт сырых данных — отдельный этап, вне MVP.

### FR-10. Telegram-бот (чат)
- **FR-10.1.** Команды: `/start`, `/summary`, `/report`, `/ask`, `/alerts`, `/sync`, `/settings`, `/help`.
- **FR-10.2.** Пошаговые сценарии с inline-кнопками; приём свободного текста (→ ИИ); приём файлов (себестоимость).
- **FR-10.3.** Ограничения Telegram: сообщение ≤ 4096 символов (разбиение), файл ≤ 50 МБ, rate limit, retry.
- **FR-10.4.** Понятные сообщения об ошибках, логирование.
- **FR-10.5.** Вебхук с `secret_token`, проверка `X-Telegram-Bot-Api-Secret-Token`; `allowed_updates`: `message`, `callback_query`.

### FR-11. Telegram Mini App
- **FR-11.1.** Запуск из меню-кнопки бота (Main Mini App); авторизация по `initData` → JWT.
- **FR-11.2.** Экраны: Сводка, все дашборды, Отчёты, AI-чат, Товары/себестоимость, Настройки (токены, allowlist, расписание, пороги), Статус синхронизации.
- **FR-11.3.** Фильтры, сравнение периодов, графики, таблицы с сортировкой, drill-down, экспорт.
- **FR-11.4.** Адаптив, включая широкоэкранную компоновку (`≥1024px`: верхняя шапка, боковая навигация и контент до 1440px; `≥1200px`: двухколоночные «Настройки» и «Себестоимость»), светлая/тёмная тема Telegram (`--tg-theme-*`, событие `themeChanged`), `BackButton`, safe area, deep-link через `start_param`.
- **FR-11.5.** Кнопка «Спросить ИИ» с контекстом текущего экрана.
- **FR-11.6.** Вне Telegram — заглушка.

### FR-12. Алерты
- **FR-12.1.** Настраиваемые правила: OOS, падение продаж/выручки, ДРР выше лимита, рейтинг ниже порога, рост возвратов, штрафы/удержания, ошибка синхронизации, цена ниже порога.
- **FR-12.2.** Расписание проверки, антиспам (cooldown), доставка в личку, журнал.
- **FR-12.3.** Стартовые пороги задаются после первых 2 недель данных.

### FR-13. ИИ-слой (DeepSeek)
- **FR-13.1.** Провайдер DeepSeek (OpenAI-совместимый API; на декабрь 2026 — `deepseek-flash` / `deepseek-v4-pro`), доступ через абстракцию `IChatClient` (`Microsoft.Extensions.AI`) — замена провайдера без переписывания.
- **FR-13.2.** NLQ: вопрос на русском → выбор инструмента → вызов детерминированной функции → ответ (текст + таблица). LLM не вычисляет числа сама.
- **FR-13.3.** Объяснение отклонений: декомпозиция динамики по SKU, каналам, цене, рекламе, воронке.
- **FR-13.4.** Авто-инсайты: комментарий к недельному дайджесту (топ-3 изменения, причины, риски).
- **FR-13.5.** Суммаризация отзывов: темы, тональность, топ-жалобы и похвалы, примеры.
- **FR-13.6.** Рекомендации по цене/поставкам на основе расчётов (с пометкой «рекомендация»).
- **FR-13.7.** Генерация текстов (опционально): описания товаров, ответы на отзывы.
- **FR-13.8.** Guardrails: только агрегаты без ПДн; лимит 50 вопросов/день; кэш; таймауты; fallback на статическую сводку; журнал запросов/ответов и токенов.
- **FR-13.9.** Eval-набор (20–30 эталонных вопросов), точность чисел 100% относительно API.

### FR-14. Настройки и мониторинг
- **FR-14.1.** Настройки: токены, allowlist, расписание, пороги, лимиты ИИ, шаблоны.
- **FR-14.2.** Статус: последняя синхронизация, ошибки, очередь.
- **FR-14.3.** Аудит действий.
- **FR-14.4.** Health-check, структурированные логи, алерты разработчику в Telegram при сбоях.

---

## 4. Нефункциональные требования

| ID | Требование |
|---|---|
| NFR-1 | 1–10 пользователей, до 3 одновременных; без RBAC |
| NFR-2 | Дашборд ≤ 3 с (p95), `/summary` ≤ 5 с, XLSX ≤ 30 с, AI-ответ ≤ 30 с |
| NFR-3 | Доступность 99% в рабочее время; деградация без потери данных |
| NFR-4 | Синхронизация: полная раз в сутки + заказы/остатки каждые 30 мин + вручную |
| NFR-5 | TLS, шифрование токенов at rest, секреты вне репозитория, allowlist, JWT, защита от replay, rate limit, аудит |
| NFR-6 | Идемпотентность синхронизации; бэкап БД ежедневно (14 дней); проверенное восстановление |
| NFR-7 | Структурированные логи, correlation id, health-checks, `sync_runs`, алерты при сбоях |
| NFR-8 | RU, МСК, RUB, `дд.мм.гггг` (UI, XLSX и сообщения; API/БД — ISO `yyyy-MM-dd`) |
| NFR-9 | Добавление второго кабинета/маркетплейса через `account_id` без переделки схемы |
| NFR-10 | Контроль стоимости LLM: лимиты, кэш; lifecycle для S3 |
| NFR-11 | Актуальные Telegram iOS/Android/Desktop; CSP с разрешением Telegram-скрипта и iframe `web.telegram.org` |
| NFR-12 | Документация (README, ADR), миграции, скрипты деплоя, CI |

---

## 5. Источники данных

### 5.1. Wildberries Seller API
Аутентификация: `Authorization: <JWT-токен>` (без Bearer), права по категориям данных; API разбит по хостам (`content-api`, `marketplace-api`, `statistics-api`, `discounts-prices-api`, `common-api` и др.).

Ключевые группы и методы:
- Каталог/контент: `POST /content/v2/get/cards/list`, `POST /content/v2/cards/update`, `GET /content/v2/object/all`.
- Цены/остатки: `GET /api/v2/list/goods/filter`, `POST /api/v3/stocks/{warehouseId}`, `GET /api/v1/warehouse_remains`.
- Заказы FBS: `GET /api/v3/orders/new`, `GET /api/v3/orders`, `POST /api/v3/orders/stickers`, `POST /api/v3/supplies`, `PATCH /api/v3/supplies/{supplyId}/deliver`.
- Продажи/заказы (статистика): `GET /api/v1/supplier/orders`, `GET /api/v1/supplier/sales`.
- Воронка: `POST /api/analytics/v3/sales-funnel/products`, `/products/history`.
- Поиск: `POST /api/v2/search-report/*`, `POST /adv/v0/normquery/stats`.
- Реклама: `GET /adv/v3/fullstats`, `GET /api/advert/v4/fullstats`, `GET /api/advert/v3/adverts`.
- Финансы: `GET /api/finance/v1/sales-reports/list`, `GET /api/v1/account/balance`, `GET /api/v1/documents/list`.
- Возвраты/отзывы: `GET /api/v1/claims`, `GET /api/v1/feedbacks`, `GET /api/v1/questions`.
- Тарифы: `GET /api/v1/tariffs/commission`, `/box`, `/pallet`, `/return`.
- Рейтинг: `GET /api/common/v1/rating`.

### 5.2. Ozon Seller API
Аутентификация: `Client-Id` + `Api-Key`; хост `https://api-seller.ozon.ru`; почти все методы — POST. Отдельно Performance API (реклама).

Ключевые группы и методы:
- Каталог: `POST /v3/product/list`, `POST /v3/product/info/list`, `POST /v4/product/info/attributes`.
- Цены/остатки: `POST /v5/product/info/prices`, `POST /v4/product/info/stocks`, `POST /v1/analytics/turnover/stocks`.
- Отправления: `POST /v3/posting/fbo/list`, `POST /v4/posting/fbs/list`, `POST /v4/posting/fbs/unfulfilled/list`.
- Аналитика: `POST /v1/analytics/data` (часть метрик — Premium), `POST /v1/analytics/product-queries`, `POST /v1/search-queries/top`.
- Реклама (Performance): `POST /api/client/statistics`, `/api/client/statistics/attribution`, `/api/client/statistics/products/sku`.
- Финансы: `POST /v3/finance/transaction/list`, `/totals`, `/v2/finance/realization`, `/v1/finance/mutual-settlement`.
- Отчёты: `POST /v1/report/products/create`, `/v1/report/postings/create`, `/v2/report/returns/create`.
- Отзывы/вопросы: `POST /v2/review/list`, `POST /v1/question/list`.
- Возвраты: `POST /v1/returns/list`, `POST /v2/returns/rfbs/list`.
- Рейтинг: `POST /v1/rating/summary`, `/v1/rating/history`.
- Цены конкурентов: `POST /v1/pricing-strategy/competitors/list`, `POST /v1/pricing-strategy/product/info`.

### 5.3. Правила интеграций
- Типизированные `HttpClient`, rate limiting по методам, retry/backoff, идемпотентные upsert, пагинация, `sync_runs`.
- Сырые ответы — в raw-слой (JSONB/S3), retention 90 дней.
- Лимиты API и глубина истории — уточняются при подключении токенов.
- Токены — только в зашифрованном виде; не логируются.
- Mock-режим для разработки без токенов.

---

## 6. Метрики и аналитика

### 6.1. Реестр метрик (базовый набор)
Точные формулы и пороги фиксируются в `docs/metrics.md`; ниже — определения верхнего уровня.

| Метрика | Определение |
|---|---|
| GMV заказанный | Σ (цена × количество) по заказам за период |
| GMV выкупленный | Σ по выкупам (WB `sales`, Ozon — доставленные/реализация) |
| Заказы / выкупы / отмены / возвраты | Количество по нормализованным статусам |
| Конверсия шага воронки | Следующее событие / предыдущее (просмотр → корзина → заказ → выкуп) |
| Средний чек | GMV / число заказов |
| Комиссия, логистика, хранение, эквайринг | По финансовым отчётам МП |
| ДРР | Рекламные расходы / GMV выкупленный × 100% |
| ROAS | Атрибутированная выручка / рекламные расходы |
| Net revenue | Выкупы − комиссия − логистика − хранение − эквайринг − удержания/штрафы |
| Contribution margin | Net revenue − реклама − COGS − упаковка − прочие прямые |
| Маржинальность | Contribution margin / выкупленная выручка × 100% |
| Days of cover | Остаток / средние дневные продажи (14/30 дней) |
| OOS-дни / упущенные продажи | Дни с нулевым остатком; оценка = OOS-дни × прогноз дневных продаж |
| Return rate | Возвраты / доставленные |
| ABC | A — 80% выручки/маржи, B — 15%, C — 5% (пороги настраиваемые) |
| XYZ | Коэффициент вариации спроса по периодам |

### 6.2. Дашборды
1. **Сводка** — GMV, выручка, margin, ДРР, динамика, алерты.
2. **Воронка** — шаги и конверсии, сравнение периодов, по SKU/категориям.
3. **Ассортимент** — ABC/XYZ, новинки, dead stock, вклад в маржу.
4. **Стоки** — остатки по складам, days of cover, OOS, оборачиваемость.
5. **Реклама** — кампании, ДРР/ROAS, ставки, поисковые кластеры.
6. **Отзывы** — рейтинг, динамика, тональность, темы, ответы.
7. **Поиск** — запросы, позиции, доля заказов, конверсия.
8. **Финансы** — сверка, удержания, штрафы, выплаты.
9. **Поставки** — план/факт, приёмка, расхождения.
10. **Цены** — цены, скидки, конкуренты (Ozon), индекс цены.

---

## 7. ИИ-слой

### 7.1. Принципы
- LLM не считает числа: только выбирает инструмент и формулирует ответ по результату детерминированного расчёта.
- Семантический слой метрик — единый реестр определений; инструменты (`tools`) вызывают сервисы аналитики.
- Только агрегированные данные, без ПДн; `initData`, токены и персональные данные в LLM не уходят.
- Провайдер за абстракцией `IChatClient`: DeepSeek → при необходимости YandexGPT/GigaChat/локальная модель.

### 7.2. Сценарии v1.0
- NLQ: «почему упала выручка за неделю», «топ-10 SKU по марже», «что с OOS».
- Объяснение отклонений (декомпозиция).
- Авто-инсайты к недельному дайджесту.
- Суммаризация отзывов.
- Рекомендации по цене/поставкам (с пометкой «рекомендация»).
- Генерация текстов (опционально).

### 7.3. Инструменты (tool calling)
`get_kpi(period)`, `get_sales_by_sku(...)`, `get_funnel(...)`, `get_stock_health(...)`, `get_ads_efficiency(...)`, `get_reviews_summary(...)`, `generate_report(...)`, `explain_variance(...)`.

### 7.4. Guardrails и качество
- Лимит 50 запросов/день на пользователя, кэш, таймауты (30 с), fallback на статическую сводку.
- Журнал запросов/ответов и расхода токенов.
- Eval-набор 20–30 вопросов; прогон в CI при изменении промптов/инструментов.
- Промпты и схемы инструментов — в репозитории, версионируются.

---

## 8. Архитектура

### 8.1. Схема

```
Telegram-чат ──webhook──┐
Telegram Mini App (Angular) ──HTTPS/REST──┐
                                          ▼
                        ASP.NET Core 10 (модульный монолит)
  ├ Telegram-адаптер (Telegram.Bot)       ├ REST API (JWT)
  ├ Аналитика (метрики, семантический слой) ├ Отчёты (ClosedXML → S3)
  ├ AI-оркестратор (Microsoft.Extensions.AI → DeepSeek)
  ├ Интеграции WB / Ozon (rate limit, retry)
  └ Quartz: синхронизация, отчёты, алерты, дайджесты
          │
  PostgreSQL   S3 (Silo локально / Object Storage в проде)    Caddy (TLS, позже)
```

### 8.2. Стек
| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql, Quartz.NET, Telegram.Bot, ClosedXML, Microsoft.Extensions.AI |
| БД | PostgreSQL 17 |
| Хранилище | S3-совместимое (Silo локально; ADR 0002) |
| Frontend | Angular 22, Angular Material, Chart.js, hash-роутинг |
| Наблюдаемость | Serilog, OpenTelemetry, health-checks |
| Тесты | xUnit, Testcontainers, WireMock.Net, Playwright |
| Инфраструктура | Docker Compose, GitHub Actions, Caddy (прод) |

### 8.3. Проекты backend
| Проект | Ответственность |
|---|---|
| `MpAnalytics.Api` | Хост: REST API, webhook, auth, статика Angular, OpenAPI, composition root |
| `MpAnalytics.Core` | Домен, метрики, семантический слой, абстракции (без EF/HTTP) |
| `MpAnalytics.Infrastructure` | EF Core/PostgreSQL, коннекторы WB/Ozon, S3, XLSX, Telegram, sync, шифрование |
| `MpAnalytics.Ai` | DeepSeek, tool calling, промпты, guardrails, учёт токенов |
| `MpAnalytics.Jobs` | Quartz-задачи |
| `MpAnalytics.Contracts` | DTO запросов/ответов |
| `MpAnalytics.UnitTests` | Метрики, `initData`, ABC/XYZ, allowlist |
| `MpAnalytics.IntegrationTests` | API, БД (Testcontainers), WireMock |

Зависимости: `Api → Core, Infrastructure, Ai, Jobs, Contracts`; `Infrastructure → Core, Contracts`; `Ai → Core`; `Jobs → Core, Infrastructure`; `Contracts` без зависимостей. Циклов нет.

### 8.4. Локальная разработка и прод
- Локально: `docker compose up --build -d --wait` поднимает полный стек (PostgreSQL + Silo + API + web с nginx; ADR 0012); для разработки без контейнеров — `docker compose up -d --wait postgres s3`, `dotnet watch run`, `ng serve` с proxy `/api`.
- Dev-auth: `/api/v1/auth/dev` только в Development.
- Демо-данные и mock-коннекторы для разработки без токенов.
- Проверка в реальном Telegram — после появления токена бота: HTTPS-туннель (cloudflared), webhook и menu button на туннельный URL.
- Production-артефакты (ADR 0013): `deploy/compose.prod.yaml` (PostgreSQL,
  one-shot `migrate`, API и web во внутренней сети, Caddy 80/443, внешний S3),
  `deploy/Caddyfile` (TLS/HSTS), `deploy/env/production.env.example` (только
  заглушки), `deploy/runbook.md`; CLI API `--migrate` и `--allow-user`;
  production-валидация отклоняет development-заглушки секретов; OpenAPI и
  dev-auth в Production не регистрируются.
- Бэкапы и восстановление (NFR-6): `scripts/backup-db.sh` (pg_dump custom,
  SHA-256, retention 14 дней), `scripts/restore-db.sh`,
  `scripts/verify-backup.sh` (восстановление во временную БД); cron и
  offsite-копирование — в `deploy/runbook.md`, CI проверяет backup/verify.
- CSP и security-заголовки Mini App отдаёт nginx (`web/nginx.conf`):
  `script-src 'self' https://telegram.org`, `frame-ancestors` Telegram,
  `Permissions-Policy`, `/telegram/webhook` proxy; production-сборка Angular
  без inline-скриптов (`inlineCritical: false`). Аудит действий —
  `audit_log`/`GET /api/v1/audit`, correlation id — `X-Correlation-Id` и scope
  в JSON-логах (ADR 0013).

---

## 9. Модель данных (основные таблицы)

`allowed_users` (username, telegram_user_id, is_active), `users`, `accounts` (маркетплейс, зашифрованные ключи), `products`, `product_links`, `cost_history`, `orders`, `order_items`, `sales`, `stocks_snapshot`, `prices_snapshot`, `funnel_daily`, `ad_stats_daily`, `search_query_daily`, `finance_operations`, `reviews`, `questions`, `returns`, `supplies`, `alert_rules`, `alerts`, `report_jobs`, `sync_runs`, `raw_payloads`, `ai_messages`, `ai_usage`, `audit_log`.

Слои: raw (сырые ответы) → normalized (факты) → marts (витрины/materialized views для дашбордов).
Конвенции: `Guid` v7 для сущностей; Telegram ID — `bigint`; деньги `numeric(18,2)`; время `timestamptz` UTC; snake_case в БД; миграции только через EF Core.

---

## 10. Внутренний API (черновик контракта)

| Метод | Назначение |
|---|---|
| `POST /api/v1/auth/telegram` | Вход по `initData` → JWT |
| `POST /api/v1/auth/dev` | Dev-вход (только Development) |
| `GET /api/v1/me` | Текущий пользователь |
| `GET /api/v1/dashboard/{summary, funnel, assortment, stocks, ads, reviews, search, finance, supplies, prices}` | Данные дашбордов (фильтры: период, МП, категория, SKU, склад) |
| `POST /api/v1/reports` | Создать отчёт (тип, период) → job id |
| `GET /api/v1/reports`, `GET /api/v1/reports/{id}` | Список/статус/ссылка |
| `POST /api/v1/ai/ask` | Вопрос к ИИ (с контекстом экрана) |
| `POST /api/v1/sync`, `GET /api/v1/sync/status` | Ручная синхронизация и статус |
| `GET /api/v1/settings`, `PUT /api/v1/settings/*` | Токены, allowlist, расписание, пороги |
| `POST /telegram/webhook` | Вебхук бота (secret header) |

Ошибки — `ProblemDetails` (RFC 7807); даты — ISO (UTC), отображение — МСК; версионирование — `/api/v1`.

---

## 11. Безопасность

- HTTPS обязателен (Mini App, webhook).
- `initData` проверяется только на сервере; бот-токен и секреты — только в ENV/секретах, не в Angular и не в git.
- HMAC-сравнение constant-time; `auth_date` ≤ 24 ч; JWT 1 ч; re-auth по 401.
- `initData` — bearer-credential: не логировать, не передавать в query string.
- Вебхук: проверка `X-Telegram-Bot-Api-Secret-Token`.
- Allowlist: username → привязка к `user.id`, далее доступ по ID.
- CSP: разрешить `https://telegram.org` и iframe `https://web.telegram.org` / `https://*.telegram.org`.
- Шифрование токенов WB/Ozon at rest; аудит действий; rate limiting; Dependabot/CodeQL; аудит пакетов.
- Логи — без `initData`, токенов и ПДн.

---

## 12. Подходы к разработке

### 12.1. Процесс
- Спринты 2 недели (спринт 0 — 1 неделя), вертикальные срезы, демо в конце спринта.
- Trunk-based: короткие ветки, conventional commits, PR + self-review/AI-review, squash-merge; `main` всегда рабочий.
- Feature flags; Definition of Ready/Done; ADR на значимые решения; CHANGELOG.
- Риск-ориентированность: сначала `initData`, доступ к API, сверка метрик, потом остальные дашборды.
- 1 разработчик + AI-агенты: WIP 1–2 задачи, максимум автоматизации.

### 12.2. Архитектура и код
- Модульный монолит, vertical slice внутри модулей, тонкий API-слой.
- EF Core code-first миграции; витрины — SQL views/materialized views.
- Интеграции за антикоррупционным слоем; mock-клиенты; идемпотентные upsert; `sync_runs`.
- `IOptions<T>` с валидацией; секреты — только через ENV.
- Идемпотентность и data quality: сверки, метрики свежести, алерты.

### 12.3. Качество
- Пирамида тестов: юнит (формулы, `initData`, ABC/XYZ) → интеграционные (Testcontainers, WireMock) → контрактные (OpenAPI) → e2e (Playwright).
- «Золотые» тесты метрик против ручных/Excel-расчётов.
- Фикстуры `initData` из iOS/Android/Desktop/Web (с `signature` и без, просроченные, поддельные).
- Статические проверки: nullable, analyzers, `dotnet format`, ESLint/Prettier, strict TS.
- CI-гейты: build → tests → lint → docker build; красный CI = merge запрещён.
- Наблюдаемость: Serilog, OpenTelemetry, health-checks, аудит.

### 12.4. Frontend
- Angular 22: standalone, signals, functional guards/interceptors, lazy routes, OnPush.
- Структура: `core/` (auth, telegram, api), `shared/` (UI, charts, pipes), `layout/`, `features/<экран>/`.
- Состояние — signals, без NgRx. Типизированный клиент — из OpenAPI.
- Angular Material + Chart.js; тема Telegram; hash-роутинг.

### 12.5. AI-агенты в разработке
- `AGENTS.md` в корне: структура, команды, конвенции, запреты, DoD.
- Спецификации задач — в `docs/tasks/`; агент работает по письменному ТЗ.
- AI: скаффолдинг, тесты, миграции, рефакторинг, ревью. Решения и ответственность — на разработчике.
- Агент не коммитит в `main`, не видит реальных токенов; все изменения проходят CI.

### 12.6. AI в продукте
- Семантический слой → tool calling → детерминированный расчёт → LLM только формулирует.
- Промпты в репозитории, eval в CI, лимиты/кэш/таймауты/fallback, провайдер за абстракцией.

---

## 13. План реализации

Допущение: 1 разработчик, занят полноценно, AI-агенты как ассистенты; спринты по 2 недели (спринт 0 — 1 неделя).

| Спринт | Срок | Содержание | Результат |
|---|---|---|---|
| 0 | 1 нед | Репозиторий, CI, Docker Compose (PostgreSQL + Silo), скелет API и Angular, health, EF-миграция, `allowed_users`, валидатор `initData` + тесты, dev-auth, заглушка «Сводка» | Локальный стенд работает; авторизация покрыта тестами |
| 1 | 2 нед | WB-коннектор: токен, каталог, цены, остатки, заказы/продажи, `sync_runs`; mock-режим | Данные WB за 30 дней в БД |
| 2 | 2 нед | Ozon-коннектор; сопоставление SKU (авто + ручное); COGS-модель (без импорта) | Единый каталог WB+Ozon |
| 3 | 2 нед | Семантический слой метрик; P&L/сводка; XLSX-отчёты; S3; бот: `/start`, `/summary`, `/report` | Отчёт в чате по команде |
| 4 | 2 нед | Mini App v1: auth-поток, тема, роутинг, Сводка, Отчёты, Настройки | Mini App открывается в Telegram |
| 5 | 2 нед | Дашборды: ассортимент (ABC/XYZ), стоки/OOS, реклама (ДРР/ROAS) | 3 дашборда с фильтрами |
| 6 | 2 нед | AI v1: NLQ через tool calling, объяснение отклонений, недельный дайджест, суммаризация отзывов, eval-набор | `/ask` и AI-чат работают |
| 7 | 2 нед | Дашборды: отзывы, поиск, финансы/сверка, поставки, цены/конкуренты; алерты; импорт себестоимости (Excel/1С-файл/ручной ввод) | Все 10 дашбордов, алерты, юнит-экономика |
| 8 | 1–2 нед | Нагрузочная/security-проверка, бэкап/восстановление, документация, приёмка | Версия 1.0, передача |

**Границы:** MVP — спринты 0–6 (~13 недель). Версия 1.0 — спринты 0–8 (~16–17 недель). При частичной занятости сроки масштабируются.

**DoD задачи/спринта:** код + тесты + миграция + логи + feature flag + демонстрация + запись в CHANGELOG/ADR (если нужно).

**DoR:** понятная задача, критерии приёмки, зависимости, оценка.

---

## 14. Риски

| Риск | Митигация |
|---|---|
| Лимиты/изменения API WB/Ozon | Абстракции, rate limiter, `sync_runs`, мониторинг, фикстуры |
| Нет Ozon Premium | Feature flags, деградация без ошибок |
| Качество COGS и сопоставления SKU | Валидация, ручное подтверждение, отчёт о несопоставленных |
| Галлюцинации ИИ | Tool calling, eval, запрет на расчёт чисел моделью |
| Зависимость от DeepSeek | `IChatClient`, замена провайдера |
| Расползание объёма («все дашборды») | Жёсткая очередь спринтов, MoSCoW |
| Bus factor одного разработчика | Документация, ADR, автотесты, AGENTS.md |
| Нет токенов/сервера на старте | Mock-режим, dev-auth, локальный стенд, прод-задел в репо |
| Утечка секретов | ENV/секреты, шифрование, запрет логирования `initData`, аудит |

---

## 15. Открытые вопросы и допущения

Пока ответа нет — работаем по дефолтам; при изменении — обновляем документ.

| Вопрос | Дефолт |
|---|---|
| DeepSeek: отправка агрегатов в облако (юрисдикция КНР) | Да, только агрегаты без ПДн; провайдер за абстракцией |
| 1С: конфигурация и способ обмена | Этап 1 — файл Excel/CSV; этап 2 — HTTP/OData |
| Совпадение артикулов WB/Ozon/1С | Авто по артикулу + ручное подтверждение |
| Бэкфилл истории | 12 мес. заказов/продаж/финансов (что отдаст API); остальное — с запуска |
| Ozon Premium | Feature flags; без подписки часть метрик скрыта |
| Сервер/домен | Появятся позже; Yandex Cloud, 1 VM (4 vCPU/8 ГБ), Caddy |
| Расписание | Дайджест 09:00 МСК; недельный — пн 09:00 МСК |
| Пороги алертов | После первых 2 недель данных |
| Обновление себестоимости | Пользователь, по мере изменения; импорт — вручную/файлом |

---

## Приложение A. Структура репозитория

```
mp-analytics/
├── docs/ (PLAN.md, adr/, metrics.md, tasks/, acceptance.md)
├── scripts/ (dev-up.sh, seed-demo.sh, backup-db.sh, restore-db.sh,
│            verify-backup.sh, check-security-headers.sh, load-check.py)
├── deploy/ (compose.prod.yaml, Caddyfile, env/, runbook.md)
├── compose.yaml
├── backend/
│   ├── MpAnalytics.sln, Directory.Build.props, Directory.Packages.props
│   ├── src/MpAnalytics.{Api,Core,Infrastructure,Ai,Jobs,Contracts}
│   └── tests/MpAnalytics.{UnitTests,IntegrationTests}
├── web/                      # Angular 22
│   └── src/app/{core,shared,layout,features}
└── .github/workflows/ (ci.yml, codeql.yml)
```

## Приложение B. Глоссарий

- **Mini App** — веб-приложение, открываемое внутри Telegram.
- **initData** — подписанная Telegram строка с данными пользователя и сессии.
- **Выкуп** — фактическая продажа после получения заказа покупателем.
- **ДРР** — доля рекламных расходов в выручке.
- **ROAS** — возврат на рекламные расходы.
- **OOS** — товар закончился на складе.
- **Days of cover** — запас в днях продаж.
- **COGS** — себестоимость проданных товаров.

## История изменений

| Версия | Дата | Изменения |
|---|---|---|
| 1.0 | 2026-12-26 | Первая зафиксированная версия: ФТ, НФТ, архитектура, ИИ, подходы, план |
| 1.1 | 2026-12-26 | Локальное S3-хранилище — Silo вместо MinIO (ADR 0002); исправлена ссылка на PLAN.md в структуре |
| 1.2 | 2026-12-27 | Полный стек в Docker Compose (API + web + PostgreSQL + Silo) и оптимизированная сборка образов (ADR 0012) |
| 1.3 | 2026-12-28 | v1.0: production Compose/Caddy/runbook, backup/restore, аудит и correlation id, CSP/security headers, load-check и приёмка (ADR 0013) |
| 1.4 | 2026-12-28 | TTL presigned-ссылок отчётов по умолчанию 1 ч вместо 24 ч, проверка будущего `auth_date`, отзыв JWT при деактивации allowlist; остальные Medium/Low-исправления ревью (ADR 0015) |
| 1.5 | 2026-12-28 | Формат отображаемых дат унифицирован как `дд.мм.гггг` (раздел 2 и NFR-8) в соответствии со спринт-спецификациями и `docs/metrics.md`; API/БД сохраняют ISO `yyyy-MM-dd` (ADR 0015) |
| 1.6 | 2026-12-28 | В Development Mini App автоматически открывает полный интерфейс вне Telegram и использует `/api/v1/auth/dev` вместо проверки `initData`/allowlist; production-поведение и заглушка сохранены (FR-1.6, ADR 0016) |
| 1.7 | 2026-12-28 | Широкоэкранная компоновка Mini App: с 1024px верхняя шапка, боковая навигация 240px и контент до 1440px, с 1200px двухколоночные «Настройки» и «Себестоимость»; мобильная раскладка и `BackButton` сохранены (FR-11.4, ADR 0017) |
