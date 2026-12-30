# ADR 0021 — Приведение live-клиентов WB и Ozon к актуальным API и лимитам

- Статус: Принято
- Дата: 2026-12-30
- Опирается на: ADR 0004, ADR 0005, ADR 0014
- Затрагивает: `backend/src/MpAnalytics.Core/{Wb,Ozon}/**`,
  `backend/src/MpAnalytics.Infrastructure/Integrations/{Wb,Ozon,Common}/**`,
  `backend/tests/**`

## Контекст

Синхронизация с реальными ключами падала с `400` у Ozon и `404` у
Wildberries: часть эндпоинтов и форматов запросов/ответов, заложенных в
исходных live-клиентах, устарела или была выведена из эксплуатации.
Например, WB `/api/v1/supplier/stocks` отключён, Ozon
`/v3/finance/transaction/list` возвращает `404`, а отправления Ozon требуют
cursor-пагинацию и вложенный объект цены. Кроме того, исходные значения
`*PerMinute` для ряда методов были выше опубликованных лимитов провайдеров:
это приводило к `429` и создавало риск блокировки реальных ключей.

## Решение

### Wildberries

Live-клиент использует актуальные методы и форматы:

- остатки — `POST /api/analytics/v1/stocks-report/wb-warehouses` с
  пагинацией `limit`/`offset`;
- цены — `GET /api/v2/list/goods/filter` с ответом `data.listGoods`;
- воронка — список товаров `/api/analytics/v3/sales-funnel/products` и
  история `/api/analytics/v3/sales-funnel/products/history`; период истории
  ограничивается последними 7 днями, как требует API;
- отзывы и вопросы — `GET /api/v1/feedbacks` и `GET /api/v1/questions` на
  `FeedbacksBaseUrl`;
- поисковые запросы — `/api/v2/search-report/product/search-texts` по
  батчам `nmIds` до 50;
- финансы — `POST /api/finance/v1/sales-reports/detailed` на
  `FinanceBaseUrl` с `limit=100000` и пагинацией по `rrdId`;
- поставки — `POST /api/v1/supplies` и `GET /api/v1/supplies/{id}` с
  `isPreorderID` для незапланированных поставок;
- реклама — `GET /adv/v1/promotion/count` и `GET /adv/v3/fullstats` с
  query-параметрами `ids` (до 50), `beginDate`, `endDate`; в статистику
  попадают только кампании статусов `7`, `9`, `11`, а завершённые (`7`) —
  только если `changeTime` не раньше начала периода синхронизации.

Добавлены базовые URL `AnalyticsBaseUrl`, `FeedbacksBaseUrl`,
`FinanceBaseUrl`, `SuppliesBaseUrl`. Значения по умолчанию приведены к
документированным лимитам: cards 100/мин, prices 60/мин, stocks 1/мин,
orders/sales 1/мин, ads 3/мин, funnel 3/мин, search 3/мин,
reviews/questions 60/мин, finance 1/мин, supplies 30/мин. Лимитер добавляет
5% запаса к интервалу, чтобы граничный джиттер не вызывал `429`.

### Ozon

Live-клиент переведён на:

- отправления FBO/FBS — `/v3/posting/fbo/list` и `/v4/posting/fbs/list` с
  cursor-пагинацией;
- отзывы — `/v2/review/list`, вопросы — `/v1/question/list`,
  поисковые запросы — `/v1/search-queries/top`;
- воронку — `/v1/analytics/data` с разбором `result.data` как массива
  строк (и объектного `items` для совместимости);
- финансы — `/v1/finance/accrual/types` и
  `/v1/finance/accrual/by-day` вместо удалённого `/v3/finance/transaction/list`;
- поставки — `/v3/supply-order/list` и `/v3/supply-order/get` батчами;
- цены конкурентов — индексы из `/v5/product/info/prices`.

Лимиты: funnel 1/мин (документированный предел `/v1/analytics/data`),
supplies 30/мин (1800/час), остальные методы — 60/мин при общем лимите
50 запросов/сек на Client ID; лимитер также добавляет 5% запаса.
Для `/v1/analytics/data` сохраняется ограничение Ozon в 50 запросов/сутки
для тарифов без Premium Plus/Pro.

### Общий транспорт

`ApiRequestExecutor` добавляет в сообщение об ошибке путь и санитизированную
сводку ответа провайдера (без заголовков авторизации и ключей), учитывает
стандартный `Retry-After` и заголовок WB `X-Ratelimit-Retry`. Повторы
остаются ограниченными `MaxRetries` с экспоненциальной задержкой.

## Последствия

- Полная синхронизация WB и Ozon занимает больше времени: провайдеры
  ограничивают частоту запросов (например, история воронки WB — 3 запроса
  в минуту, финансы WB — 1 запрос в минуту, воронка Ozon — 1 запрос в
  минуту).
- Воронка WB хранит только последние 7 дней: более длинная история
  доступна API только через CSV-отчёты с подпиской Джем.
- Запросы к опциональным разделам Ozon (отзывы, вопросы, поисковые
  запросы) при отсутствии подписки по-прежнему пропускаются по `401/403`
  без остановки синхронизации.
- Схема БД не меняется; миграции не требуются.
