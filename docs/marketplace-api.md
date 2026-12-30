# Актуальные API маркетплейсов Ozon и Wildberries

Снимок официальной документации: **30.12.2026**.

Источники:

- Ozon Seller API: OpenAPI-спецификация `https://dev.ozon.ru` (498 методов, база `https://api-seller.ozon.ru`).
- Ozon Performance API: OpenAPI-спецификация `https://dev.ozon.ru` (48 методов, база `https://api-performance.ozon.ru`).
- Wildberries API: официальные Swagger-разделы `https://dev.wildberries.ru` (284 метода в 13 разделах).

Документ фиксирует снимок на дату и не является заменой официальной документации: при изменении API маркетплейса снимок и код нужно обновлять вместе.

## 1. Модели доступа

### Ozon Seller API

- Базовый ключ продавца: заголовки `Client-Id` и `Api-Key`, хост `https://api-seller.ozon.ru`.
- Через Seller API работает всё, кроме рекламного блока: товары, цены, остатки, отправления FBO/FBS, аналитика, отзывы, вопросы, поисковые запросы, начисления и заявки на поставку.
- Платные подписки Ozon (`Premium`, `Premium Plus`, `Premium Pro`, «Управление отзывами») не являются отдельным API-ключом и не относятся к Performance API. Они влияют на доступность или лимиты отдельных методов Seller API:
  - `/v2/review/list` — по документации нужна подписка «Управление отзывами» или Premium Pro;
  - `/v1/question/list` — по документации нужен Premium Plus;
  - `/v1/search-queries/top` — по документации нужен Premium Pro;
  - `/v1/analytics/data` — без Premium Plus доступны данные за последние 3 месяца, есть ограничения по группировкам/метрикам и лимит 50 запросов в сутки; для Premium Plus/Pro ограничений нет, но действует лимит 1 запрос в минуту.
- Если метод возвращает `401/403`, блок в mp-analytics пропускается с предупреждением в результате запуска.

### Ozon Performance API

- Отдельный ключ `PerformanceApiKey` и отдельный хост `https://api-performance.ozon.ru`.
- В mp-analytics используется только для блока рекламы: `POST /api/client/campaign`, `POST /api/client/statistics`.
- Без `PerformanceApiKey` блок рекламы Ozon недоступен; остальные блоки Ozon продолжают работать с базовым Seller API-ключом.

### Wildberries API

- Один токен продавца с категориями доступа (скоупами): «Контент», «Цены и скидки», «Аналитика», «Статистика», «Продвижение», «Вопросы и отзывы», «Финансы», «Поставки» и др.
- У каждого сервиса свой хост: `content-api`, `discounts-prices-api`, `seller-analytics-api`, `statistics-api`, `advert-api`, `feedbacks-api`, `finance-api`, `supplies-api`, `common-api`.
- Если у токена нет нужной категории или метод вернул `401/403/404`, соответствующий блок пропускается с предупреждением.

### Общее окно синхронизации

Все блоки mp-analytics при первичной синхронизации берут глубину `Sync:InitialBackfillDays` (по умолчанию 30 дней). Заказы, продажи и отправления далее синхронизируются инкрементально с перекрытием `Sync:OverlapMinutes` (по умолчанию 10 минут). Ограничения методов дополнительно перечислены в карточках блоков и возвращаются API статуса синхронизации для интерфейса.

## 2. Блоки данных mp-analytics

Технические ключи блоков используются в API и БД; отображаемые разделы и названия соответствуют официальной документации маркетплейсов.

### Wildberries

| Ключ | Раздел | Блок | Требования | Ограничения методов |
|---|---|---|---|---|
| cards | Работа с товарами | Карточки товаров | Токен: «Контент» | `POST /content/v2/get/cards/list`; до 100 карточек на страницу; пагинация по курсору; лимит 100 запросов/мин. |
| prices | Работа с товарами | Цены и скидки | Токен: «Цены и скидки» | `GET /api/v2/list/goods/filter`; до 1000 товаров на страницу; пагинация по offset; лимит 60 запросов/мин. |
| ads | Маркетинг и продвижение | Кампании и статистика | Токен: «Продвижение» | `GET /adv/v1/promotion/count`, `GET /adv/v3/fullstats`; до 50 ID кампаний в запросе; период не более 31 дня; статистика за 30 дней; 3 запроса/мин. |
| funnel | Аналитика и данные | Воронка продаж | Токен: «Аналитика» | `POST /api/analytics/v3/sales-funnel/products`, `/history`; сводка до 365 дней, синхронизация 30 дней; дневная история — только последние 7 дней; батчи по 20 nmId; 3 запроса/мин. |
| reviews | Общение с покупателями | Отзывы | Токен: «Вопросы и отзывы» | `GET /api/v1/feedbacks`; до 5000 отзывов в ответе; постранично `take/skip`; 60 запросов/мин; при 401/403 — предупреждение и пропуск. |
| questions | Общение с покупателями | Вопросы | Токен: «Вопросы и отзывы» | `GET /api/v1/questions`; до 10 000 вопросов в ответе (`take + skip ≤ 10 000`); 60 запросов/мин; при 401/403 — предупреждение и пропуск. |
| search | Аналитика и данные | Поисковые запросы по вашим товарам | Токен: «Аналитика» | `POST /api/analytics/v3/sales-funnel/products`, `POST /api/v2/search-report/product/search-texts`; limit до 30 (до 100 на тарифах Джема); батчи до 50 nmId; 3 запроса/мин. |
| finance | Документы и бухгалтерия | Финансовые отчёты | Токен: «Финансы» | `POST /api/finance/v1/sales-reports/detailed`; до 100 000 строк на страницу; пагинация по rrdId; 1 запрос/мин. |
| supplies | Поставки FBW | Информация о поставках | Токен: «Поставки» | `POST /api/v1/supplies`, `GET /api/v1/supplies/{id}`; список до 1000 на страницу; детали по каждой поставке; 30 запросов/мин. |
| stocks | История остатков | Остатки на складах WB | Токен: «Аналитика» | `POST /api/analytics/v1/stocks-report/wb-warehouses`; до 250 000 строк на страницу; 1 запрос/мин. |
| orders | Основные отчёты | Заказы | Токен: «Статистика» | `GET /api/v1/supplier/orders`; не более 80 000 строк за ответ, продолжение по `lastChangeDate`; данные хранятся 90 дней; 1 запрос/мин; окно 30 дней + перекрытие 10 мин. |
| sales | Основные отчёты | Продажи | Токен: «Статистика» | `GET /api/v1/supplier/sales`; не более 80 000 строк за ответ, продолжение по `lastChangeDate`; данные хранятся 90 дней; часть сумм может обновляться до 24 часов; 1 запрос/мин; окно 30 дней + перекрытие 10 мин. |

### Ozon

| Ключ | Раздел | Блок | Требования | Ограничения методов |
|---|---|---|---|---|
| products | Загрузка и обновление товаров | Товары | Ключ Seller API Ozon | `POST /v3/product/list`, `POST /v3/product/info/list`; до 1000 товаров на странице; до 1000 идентификаторов в запросе информации; 60 запросов/мин на каждый метод. |
| prices | Цены и остатки товаров | Цены | Ключ Seller API Ozon | `POST /v5/product/info/prices`; до 1000 товаров на страницу; пагинация по cursor; история изменения цен в API недоступна; 60 запросов/мин. |
| ads | Performance API | Кампании и статистика | Ключ Performance API Ozon | `POST /api/client/campaign`, `POST /api/client/statistics`; отдельный хост `api-performance.ozon.ru`; 60 запросов/мин; без Performance-ключа блок недоступен. |
| funnel | Premium-методы | Данные аналитики | Ключ Seller API Ozon | `POST /v1/analytics/data`; без Premium Plus — данные за 3 месяца, ограничения группировок/метрик и 50 запросов/сутки; иначе Premium Plus/Pro; 1 запрос/мин; пагинация до 100 страниц × 1000 строк с предупреждением при достижении потолка. |
| reviews | Работа с отзывами | Отзывы | Ключ Seller API + подписка «Управление отзывами» или Premium Pro | `POST /v2/review/list`; до 100 отзывов на страницу; 60 запросов/мин; при 403 — предупреждение и пропуск. |
| questions | Работа с вопросами и ответами | Вопросы | Ключ Seller API + подписка Premium Plus | `POST /v1/question/list`; до 100 вопросов на страницу; 60 запросов/мин; при 403 — предупреждение и пропуск. |
| search | Premium-методы | Популярные поисковые запросы | Ключ Seller API + подписка Premium Pro | `POST /v1/search-queries/top`; limit 50, offset до 1000; при достижении offset 1000 — предупреждение о неполноте; 60 запросов/мин. |
| finance | Прочие методы | Начисления | Ключ Seller API Ozon | `POST /v1/finance/accrual/types`, `POST /v1/finance/accrual/by-day`; Beta-методы; запрос по дням с пагинацией `last_id`; 60 запросов/мин. |
| supplies | Доставка FBO | Заявки на поставку | Ключ Seller API Ozon | `POST /v3/supply-order/list`, `POST /v3/supply-order/get`; до 1800 запросов/час (клиентский лимит 30/мин с запасом); список до 100, детали батчами до 50 ID. |
| competitor_prices | Цены и остатки товаров | Цены конкурентов | Ключ Seller API Ozon | `POST /v5/product/info/prices` (поле `price_indexes`); до 1000 товаров на страницу; 60 запросов/мин. |
| stocks | Цены и остатки товаров | Остатки | Ключ Seller API Ozon | `POST /v4/product/info/stocks`; до 1000 товаров на страницу; пагинация по cursor; 60 запросов/мин. |
| fbo_postings | Доставка FBO | Отправления | Ключ Seller API Ozon | `POST /v3/posting/fbo/list`; период запроса не более года; до 100 отправлений на страницу; 120 запросов/мин; окно 30 дней + перекрытие 10 мин. |
| fbs_postings | Обработка заказов FBS и rFBS | Отправления | Ключ Seller API Ozon | `POST /v4/posting/fbs/list`; период запроса не более года; до 100 отправлений на страницу; 120 запросов/мин; окно 30 дней + перекрытие 10 мин. |

## 3. Полный каталог Ozon Seller API

Сгруппировано по официальным разделам OpenAPI. Колонка «Используется» относится к текущим блокам mp-analytics.

### APIkey / Информация по API-ключу (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/roles` | Получить список ролей и методов по API-ключу | — |

### SellerInfo / Информация по кабинету продавца (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/seller/info` | Информация о кабинете продавца | — |
| `POST` | `/v1/seller/ozon-logistics/info` | Информация о подключении Ozon Доставки | — |

### CategoryAPI / Атрибуты и характеристики Ozon (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/description-category/tree` | Дерево категорий и типов товаров | — |
| `POST` | `/v1/description-category/attribute` | Список характеристик категории | — |
| `POST` | `/v1/description-category/attribute/values` | Справочник значений характеристики | — |
| `POST` | `/v1/description-category/attribute/values/search` | Поиск по справочным значениям характеристики | — |
| `POST` | `/v1/product/placement-zone/info` | Получить зоны размещения товаров по SKU перед поставкой | — |

### ProductAPI / Загрузка и обновление товаров (20)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v3/product/import` | Создать или обновить товар | — |
| `POST` | `/v1/product/import/info` | Узнать статус добавления или обновления товара | — |
| `POST` | `/v1/product/import-by-sku` | Создать товар по SKU | — |
| `POST` | `/v1/product/attributes/update` | Обновить характеристики товара | — |
| `POST` | `/v1/product/pictures/import` | Загрузить или обновить изображения товара | — |
| `POST` | `/v2/product/pictures/import` | Загрузить или обновить изображения товара | — |
| `POST` | `/v3/product/list` | Список товаров | да |
| `POST` | `/v1/product/rating-by-sku` | Получить контент-рейтинг товаров по SKU | — |
| `POST` | `/v3/product/info/list` | Получить информацию о товарах по идентификаторам | да |
| `POST` | `/v4/product/info/attributes` | Получить описание характеристик товара | — |
| `POST` | `/v1/product/info/description` | Получить описание товара | — |
| `POST` | `/v4/product/info/limit` | Лимиты на ассортимент, создание и обновление товаров | — |
| `POST` | `/v1/product/update/offer-id` | Изменить артикулы товаров из системы продавца | — |
| `POST` | `/v1/product/archive` | Перенести товар в архив | — |
| `POST` | `/v1/product/unarchive` | Вернуть товар из архива | — |
| `POST` | `/v2/products/delete` | Удалить товар без SKU из архива | — |
| `POST` | `/v1/product/info/subscription` | Количество подписавшихся на товар пользователей | — |
| `POST` | `/v1/product/related-sku/get` | Получить связанные SKU | — |
| `POST` | `/v2/product/pictures/info` | Получить изображения товаров | — |
| `POST` | `/v1/product/info/wrong-volume` | Список товаров с некорректными ОВХ | — |

### BarcodeAPI / Штрихкоды товаров (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/barcode/add` | Привязать штрихкод к товару | — |
| `POST` | `/v1/barcode/delete` | Отвязать штрихкод от товара | — |
| `POST` | `/v1/barcode/generate` | Создать штрихкод для товара | — |

### Prices&StocksAPI / Цены и остатки товаров (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/products/stocks` | Обновить количество товаров на складах | — |
| `POST` | `/v4/product/info/stocks` | Информация о количестве товаров | да |
| `POST` | `/v1/product/info/stocks-by-warehouse/fbo` | Получить информацию об остатках на складах FBO | — |
| `POST` | `/v1/product/info/warehouse/stocks` | Получить информацию по остаткам на складе FBS и rFBS | — |
| `POST` | `/v1/product/info/stocks-by-warehouse/fbs` | Информация об остатках на складах продавца (FBS и rFBS) | — |
| `POST` | `/v2/product/info/stocks-by-warehouse/fbs` | Получить информацию об остатках на складах продавца | — |
| `POST` | `/v1/product/import/prices` | Обновить цену | — |
| `POST` | `/v1/product/action/timer/update` | Обновить таймер актуальности ограничений для акций и стратегий | — |
| `POST` | `/v1/product/action/timer/status` | Получить статус установленного таймера | — |
| `POST` | `/v5/product/info/prices` | Получить информацию о цене товара | да |
| `POST` | `/v1/product/info/discounted` | Узнать информацию об уценке и основном товаре по SKU уценённого товара | — |
| `POST` | `/v1/product/update/discount` | Установить скидку на уценённый товар | — |

### Promos / Акции Ozon (16)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/v1/actions` | Список акций | — |
| `POST` | `/v1/actions/candidates` | Список доступных для акции товаров | — |
| `POST` | `/v2/actions/candidates` | Получить список товаров, которые могут участвовать в акции | — |
| `POST` | `/v1/actions/products` | Список участвующих в акции товаров | — |
| `POST` | `/v2/actions/products` | Получить список товаров, которые участвуют в акции | — |
| `POST` | `/v1/actions/products/activate` | Добавить товар в акцию | — |
| `POST` | `/v1/actions/products/update` | Добавить или обновить товар в акции | — |
| `POST` | `/v1/actions/products/deactivate` | Удалить товары из акции | — |
| `POST` | `/v2/actions/products/deactivate` | Удалить товары из акции «Промокоды» | — |
| `POST` | `/v1/actions/discounts-task/list` | Список заявок на скидку | — |
| `POST` | `/v1/actions/discounts-task/approve` | Согласовать заявку на скидку | — |
| `POST` | `/v1/actions/discounts-task/decline` | Отклонить заявку на скидку | — |
| `POST` | `/v2/actions/auto-add/products/list` | Получить список товаров из автодобавления в акцию | — |
| `POST` | `/v2/actions/auto-add/products/candidates` | Получить список доступных товаров для автодобавления в акцию | — |
| `POST` | `/v2/actions/auto-add/products/delete` | Удалить товары из автодобавления в акцию | — |
| `POST` | `/v2/actions/auto-add/products/update` | Добавить или обновить товары в автодобавлении в акцию | — |

### PricingStrategyAPI / Стратегии ценообразования (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/pricing-strategy/competitors/list` | Список конкурентов | — |
| `POST` | `/v1/pricing-strategy/list` | Список стратегий | — |
| `POST` | `/v1/pricing-strategy/create` | Создать стратегию | — |
| `POST` | `/v1/pricing-strategy/info` | Информация о стратегии | — |
| `POST` | `/v1/pricing-strategy/update` | Обновить стратегию | — |
| `POST` | `/v1/pricing-strategy/products/add` | Добавить товары в стратегию | — |
| `POST` | `/v1/pricing-strategy/strategy-ids-by-product-ids` | Список идентификаторов стратегий | — |
| `POST` | `/v1/pricing-strategy/products/list` | Список товаров в стратегии | — |
| `POST` | `/v1/pricing-strategy/product/info` | Цена товара у конкурента | — |
| `POST` | `/v1/pricing-strategy/products/delete` | Удалить товары из стратегии | — |
| `POST` | `/v1/pricing-strategy/status` | Изменить статус стратегии | — |
| `POST` | `/v1/pricing-strategy/delete` | Удалить стратегию | — |

### Pass / Пропуски (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/pass/list` | Список пропусков | — |
| `POST` | `/v1/carriage/pass/create` | Создать пропуск | — |
| `POST` | `/v1/carriage/pass/update` | Обновить пропуск | — |
| `POST` | `/v1/carriage/pass/delete` | Удалить пропуск | — |
| `POST` | `/v1/return/pass/create` | Создать пропуск для возврата | — |
| `POST` | `/v1/return/pass/update` | Обновить пропуск для возврата | — |
| `POST` | `/v1/return/pass/delete` | Удалить пропуск для возврата | — |

### BrandAPI / Сертификаты брендов (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/brand/company-certification/list` | Список сертифицируемых брендов | — |

### CertificationAPI / Сертификаты качества (19)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/v1/product/certificate/accordance-types` | Список типов соответствия требованиям (версия 1) | — |
| `GET` | `/v2/product/certificate/accordance-types/list` | Список типов соответствия требованиям (версия 2) | — |
| `GET` | `/v1/product/certificate/types` | Справочник типов документов | — |
| `POST` | `/v2/product/certification/list` | Список сертифицируемых категорий | — |
| `POST` | `/v1/product/certification/list` | Список сертифицируемых категорий | — |
| `POST` | `/v2/product/certification/options` | Получить параметры для создания сертификата качества | — |
| `POST` | `/v2/product/certification/params` | Получить обязательные параметры для создания сертификата качества | — |
| `POST` | `/v1/product/certificate/create` | Добавить сертификаты для товаров | — |
| `POST` | `/v2/product/certificate/create` | Создать сертификат качества | — |
| `POST` | `/v1/product/certificate/bind` | Привязать сертификат к товару | — |
| `POST` | `/v1/product/certificate/delete` | Удалить сертификат | — |
| `POST` | `/v1/product/certificate/info` | Информация о сертификате | — |
| `POST` | `/v1/product/certificate/list` | Список сертификатов | — |
| `POST` | `/v1/product/certificate/product_status/list` | Список возможных статусов товаров | — |
| `POST` | `/v2/product/certificate/products/list` | Получить список товаров, которые привязаны к сертификату | — |
| `POST` | `/v1/product/certificate/products/list` | Список товаров, привязанных к сертификату | — |
| `POST` | `/v1/product/certificate/unbind` | Отвязать товар от сертификата | — |
| `POST` | `/v1/product/certificate/rejection_reasons/list` | Возможные причины отклонения сертификата | — |
| `POST` | `/v1/product/certificate/status/list` | Возможные статусы сертификатов | — |

### WarehouseAPI / Работа со складами FBS и rFBS (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/warehouse/list` | Список складов | — |
| `POST` | `/v1/delivery-method/list` | Список методов доставки склада | — |
| `POST` | `/v2/delivery-method/list` | Список методов доставки realFBS-склада | — |
| `POST` | `/v1/delivery-method/return/settings/get` | Получить информацию по возвратным настройкам rFBS и rFBS Express | — |
| `POST` | `/v2/warehouse/list` | Список складов | — |
| `POST` | `/v1/warehouse/operation/status` | Получить статус операции | — |
| `POST` | `/v1/warehouse/archive` | Перенести склад в архив | — |
| `POST` | `/v1/warehouse/unarchive` | Перенести склад из архива | — |
| `POST` | `/v1/warehouse/invalid-products/get` | Получить список товаров с ограничениями по доставке | — |
| `POST` | `/v1/warehouse/warehouses-with-invalid-products` | Получить список складов с ограниченными для доставки товарами | — |

### FBOWarehouse / Склады FBO (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/warehouse/ozon/list` | Получить список складов Ozon | — |

### PolygonAPI / Полигоны (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/polygon/create` | Создайте полигон доставки | — |
| `POST` | `/v1/polygon/bind` | Свяжите метод доставки с полигоном доставки | — |
| `POST` | `/v2/polygon/bind` | Связать метод доставки с полигоном | — |
| `POST` | `/v1/polygon/delete` | Удалить полигон из области доставки | — |
| `POST` | `/v1/polygon/list` | Получить список установленных полигонов на метод доставки | — |
| `POST` | `/v1/polygon/time/coordinates/update` | Обновить координаты полигона доставки | — |
| `POST` | `/v1/polygon/time/set` | Установить новое время доставки в полигоне | — |

### FBO / Доставка FBO (16)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/posting/fbo/list` | Список отправлений | — |
| `POST` | `/v3/posting/fbo/list` | Получить список отправлений | да |
| `POST` | `/v2/posting/fbo/get` | Информация об отправлении | — |
| `POST` | `/v1/posting/fbo/cancel-reason/list` | Причины отмены отправлений по схеме FBO | — |
| `POST` | `/v1/supply-order/status/counter` | Количество заявок по статусам | — |
| `POST` | `/v1/supply-order/bundle` | Состав поставки или заявки на поставку | — |
| `POST` | `/v3/supply-order/list` | Список заявок на поставку на склад Ozon | да |
| `POST` | `/v3/supply-order/get` | Информация о заявке на поставку | да |
| `POST` | `/v1/supply-order/timeslot/get` | Интервалы поставки | — |
| `POST` | `/v2/supply-order/timeslot/list` | Получить список доступных интервалов поставки | — |
| `POST` | `/v1/supply-order/timeslot/update` | Обновить интервал поставки | — |
| `POST` | `/v1/supply-order/timeslot/status` | Статус интервала поставки | — |
| `POST` | `/v1/supply-order/pass/create` | Указать данные о водителе и автомобиле | — |
| `POST` | `/v1/supply-order/pass/status` | Статус ввода данных о водителе и автомобиле | — |
| `POST` | `/v1/supply-order/details` | Получить подробную информацию о заявке на поставку | — |
| `GET` | `/v1/supplier/available_warehouses` | Загруженность складов Ozon | — |

### FboSupplyRequest / Создание и управление заявками на поставку FBO (27)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/cluster/list` | Информация о кластерах и их складах | — |
| `POST` | `/v2/cluster/list` | Получить информацию о макролокальных кластерах | — |
| `POST` | `/v1/warehouse/fbo/list` | Поиск точек для отгрузки поставки | — |
| `POST` | `/v1/draft/crossdock/create` | Создать черновик заявки на поставку кросс-докингом | — |
| `POST` | `/v1/draft/direct/create` | Создать черновик заявки на прямую поставку | — |
| `POST` | `/v1/draft/multi-cluster/create` | Создать черновик заявки на поставку для нескольких кластеров | — |
| `POST` | `/v2/draft/create/info` | Получить информацию о черновике заявки на поставку | — |
| `POST` | `/v2/draft/timeslot/info` | Получить список доступных таймслотов | — |
| `POST` | `/v1/cargoes/create` | Установка грузомест | — |
| `POST` | `/v2/cargoes/create/info` | Получить информацию по установке грузомест | — |
| `POST` | `/v1/cargoes/get` | Получить информацию о грузоместах | — |
| `POST` | `/v2/cargoes/get` | Получить информацию о грузоместах | — |
| `POST` | `/v1/cargoes/delete` | Удалить грузоместо в заявке на поставку | — |
| `POST` | `/v2/cargoes/delete` | Удалить грузоместа и транспортные грузоместа в заявке на поставку | — |
| `POST` | `/v1/cargoes/delete/status` | Информация о статусе удаления грузоместа | — |
| `POST` | `/v2/cargoes/delete/status` | Получить информацию о статусе удаления грузомест и транспортных грузомест | — |
| `POST` | `/v1/cargoes/rules/get` | Чек-лист по установке грузомест FBO | — |
| `POST` | `/v1/cargoes-label/create` | Сгенерировать этикетки для грузомест | — |
| `POST` | `/v1/cargoes-label/get` | Получить идентификатор этикетки для грузомест | — |
| `POST` | `/v1/supply-order/cancel` | Отменить заявку на поставку | — |
| `POST` | `/v1/supply-order/cancel/status` | Получить статус отмены заявки на поставку | — |
| `POST` | `/v1/supply-order/content/update` | Редактирование товарного состава | — |
| `POST` | `/v1/supply-order/content/update/status` | Информация о статусе редактирования товарного состава | — |
| `POST` | `/v1/supply-order/content/update/validation` | Проверить новый товарный состав | — |
| `POST` | `/v2/draft/supply/create` | Создать заявку на поставку по черновику | — |
| `POST` | `/v2/draft/supply/create/status` | Получить информацию о создании заявки на поставку | — |
| `POST` | `/v1/warehouse/fbo/seller/list` | Получить список складов продавца | — |

### FBOTransport / Работа с транспортными грузоместами FBO (11)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/cargoes/transport/activate` | Включить или отключить транспортные грузоместа в поставке | — |
| `POST` | `/v1/cargoes/transport/activate/status` | Получить статус включения или отключения транспортных грузомест | — |
| `POST` | `/v1/cargoes/transport/create` | Создать транспортное грузоместо | — |
| `POST` | `/v1/cargoes/transport/create/status` | Получить статус создания транспортного грузоместа | — |
| `POST` | `/v1/cargoes/transport/bind` | Связать или отвязать грузоместа и транспортные грузоместа | — |
| `POST` | `/v1/cargoes/transport/bind/status` | Получить статус связывания или отвязывания грузомест и транспортных грузомест | — |
| `POST` | `/v1/cargoes/supplies/get` | Получить информацию о грузоместах в поставках | — |
| `POST` | `/v1/cargoes/label/transport-by-order/create` | Сгенерировать этикетки для транспортных грузомест по идентификатору поставки | — |
| `POST` | `/v1/cargoes/label/transport-by-order/status` | Получить статус генерации этикеток для транспортных грузомест по идентификатору поставки | — |
| `POST` | `/v1/cargoes/label/transport/create` | Сгенерировать этикетки транспортных грузомест по идентификатору грузоместа | — |
| `POST` | `/v1/cargoes/label/transport/status` | Получить статус генерации этикеток транспортных грузомест по идентификатору грузоместа | — |

### FBS&rFBSMarks / Управление кодами маркировки и сборкой заказов для FBS/rFBS (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v4/posting/fbs/ship` | Собрать заказ (версия 4) | — |
| `POST` | `/v4/posting/fbs/ship/package` | Частичная сборка отправления (версия 4) | — |
| `POST` | `/v6/fbs/posting/product/exemplar/set` | Проверить и сохранить данные экземпляров | — |
| `POST` | `/v6/fbs/posting/product/exemplar/create-or-get` | Получить данные созданных экземпляров | — |
| `POST` | `/v5/fbs/posting/product/exemplar/status` | Получить статус добавления экземпляров | — |
| `POST` | `/v5/fbs/posting/product/exemplar/validate` | Валидация кодов маркировки | — |
| `POST` | `/v1/fbs/posting/product/exemplar/update` | Обновить данные экземпляров | — |

### DeliveryFBS / Доставка FBS (29)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/carriage/create` | Создание отгрузки | — |
| `POST` | `/v1/carriage/approve` | Подтверждение отгрузки | — |
| `POST` | `/v1/carriage/set-postings` | Изменение состава отгрузки | — |
| `POST` | `/v1/carriage/cancel` | Удаление отгрузки | — |
| `POST` | `/v1/carriage/delivery/list` | Список методов доставки и отгрузок | — |
| `POST` | `/v2/carriage/delivery/list` | Список методов доставки и отгрузок | — |
| `POST` | `/v2/posting/fbs/act/create` | Подтвердить отгрузку и создать документы | — |
| `POST` | `/v1/posting/carriage-available/list` | Список доступных перевозок | — |
| `POST` | `/v1/carriage/get` | Информация о перевозке | — |
| `POST` | `/v1/carriage/courier-contact/set` | Добавить или обновить контактные данные продавца для курьера | — |
| `POST` | `/v1/carriage/courier-contact/get` | Получить контактные данные продавца для курьера | — |
| `POST` | `/v1/posting/fbs/split` | Разделить заказ на отправления без сборки | — |
| `POST` | `/v2/posting/fbs/act/get-postings` | Список отправлений в акте | — |
| `POST` | `/v2/posting/fbs/act/get-container-labels` | Этикетки для грузового места | — |
| `POST` | `/v2/posting/fbs/act/get-barcode` | Штрихкод для отгрузки отправления | — |
| `POST` | `/v2/posting/fbs/act/get-barcode/text` | Значение штрихкода для отгрузки отправления | — |
| `POST` | `/v2/posting/fbs/digital/act/check-status` | Статус формирования накладной | — |
| `POST` | `/v2/posting/fbs/act/get-pdf` | Получить PDF с документами | — |
| `POST` | `/v1/carriage/act-discrepancy/pdf` | Получить акт о расхождениях по отгрузке FBS | — |
| `POST` | `/v2/posting/fbs/act/list` | Список актов по отгрузкам | — |
| `POST` | `/v2/posting/fbs/digital/act/get-pdf` | Получить лист отгрузки по перевозке | — |
| `POST` | `/v2/posting/fbs/act/check-status` | Статус отгрузки и документов | — |
| `POST` | `/v1/posting/fbs/traceable/split` | Разделить отправление с прослеживаемыми товарами | — |
| `POST` | `/v1/posting/fbs/product/traceable/attribute` | Получить список незаполненных атрибутов для прослеживаемых товаров | — |
| `POST` | `/v1/carriage/ettn/status` | Получить статус проверки электронной ТТН на прослеживаемой перевозке FBS | — |
| `POST` | `/v1/assembly/carriage/posting/list` | Получить список отправлений в отгрузке | — |
| `POST` | `/v1/assembly/carriage/product/list` | Получить список товаров в отгрузке | — |
| `POST` | `/v1/assembly/fbs/posting/list` | Получить список отправлений | — |
| `POST` | `/v1/assembly/fbs/product/list` | Получить список товаров в отправлениях | — |

### DeliveryrFBS / Доставка rFBS (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/fbs/posting/tracking-number/set` | Добавить трек-номера | — |
| `POST` | `/v2/fbs/posting/delivering` | Изменить статус на «Доставляется» | — |
| `POST` | `/v2/fbs/posting/last-mile` | Изменить статус на «Последняя миля» | — |
| `POST` | `/v2/fbs/posting/delivered` | Изменить статус на «Доставлено» | — |
| `POST` | `/v1/posting/fbs/timeslot/change-restrictions` | Доступные даты для переноса доставки | — |
| `POST` | `/v1/posting/fbs/timeslot/set` | Перенести дату доставки | — |
| `POST` | `/v1/posting/cutoff/set` | Уточнить дату отгрузки отправления | — |

### FBS / Обработка заказов FBS и rFBS (25)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v3/posting/fbs/unfulfilled/list` | Список необработанных отправлений | — |
| `POST` | `/v4/posting/fbs/unfulfilled/list` | Получить список необработанных отправлений | — |
| `POST` | `/v3/posting/fbs/list` | Список отправлений | — |
| `POST` | `/v4/posting/fbs/list` | Получить список отправлений | да |
| `POST` | `/v3/posting/fbs/get` | Получить информацию об отправлении по идентификатору | — |
| `POST` | `/v2/posting/fbs/get-by-barcode` | Получить информацию об отправлении по штрихкоду | — |
| `POST` | `/v3/posting/multiboxqty/set` | Указать количество коробок для многокоробочных отправлений | — |
| `POST` | `/v2/posting/fbs/product/country/list` | Список доступных стран-изготовителей | — |
| `POST` | `/v2/posting/fbs/product/country/set` | Добавить информацию о стране-изготовителе товара | — |
| `POST` | `/v1/posting/fbs/restrictions` | Получить ограничения пункта приёма | — |
| `POST` | `/v2/posting/fbs/package-label` | Напечатать этикетку | — |
| `POST` | `/v1/posting/fbs/package-label/create` | Создать задание на выгрузку этикеток | — |
| `POST` | `/v2/posting/fbs/package-label/create` | Создать задание на формирование этикеток | — |
| `POST` | `/v3/posting/fbs/package-label/create` | Создать задание на формирование этикеток | — |
| `POST` | `/v1/posting/fbs/package-label/get` | Получить файл с этикетками | — |
| `POST` | `/v2/posting/fbs/package-label/get` | Получить файл с этикетками | — |
| `POST` | `/v1/posting/fbs/cancel-reason` | Причины отмены отправления | — |
| `POST` | `/v2/posting/fbs/cancel-reason/list` | Причины отмены отправлений | — |
| `POST` | `/v2/posting/fbs/product/cancel` | Отменить отправку некоторых товаров в отправлении | — |
| `POST` | `/v2/posting/fbs/cancel` | Отменить отправление | — |
| `POST` | `/v2/posting/fbs/arbitration` | Открыть спор по отправлению | — |
| `POST` | `/v2/posting/fbs/awaiting-delivery` | Передать отправление к отгрузке | — |
| `POST` | `/v1/posting/fbs/pick-up-code/verify` | Проверить код курьера | — |
| `POST` | `/v1/posting/global/etgb` | Таможенные декларации ETGB | — |
| `POST` | `/v1/posting/unpaid-legal/product/list` | Список неоплаченных товаров, заказанных юридическими лицами | — |

### RFBSReturnsAPI / Возвраты товаров rFBS (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/returns/rfbs/list` | Список заявок на возврат | — |
| `POST` | `/v2/returns/rfbs/get` | Информация о заявке на возврат | — |
| `POST` | `/v1/returns/rfbs/action/set` | Передать доступные действия для rFBS возвратов | — |

### CancellationAPI / Отмены заказов (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/conditional-cancellation/list` | Получить список заявок на отмену rFBS | — |
| `POST` | `/v2/conditional-cancellation/approve` | Подтвердить заявку на отмену rFBS | — |
| `POST` | `/v2/conditional-cancellation/reject` | Отклонить заявку на отмену rFBS | — |

### ReturnsAPI / Возвраты товаров FBO и FBS (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/returns/list` | Информация о возвратах FBO и FBS | — |
| `POST` | `/v1/returns/settings/utilization/history` | Получить историю изменений автоутилизации | — |
| `POST` | `/v1/returns/settings/utilization/info` | Получить настройки автоутилизации | — |
| `POST` | `/v1/returns/settings/utilization/update` | Обновить настройки автоутилизации | — |

### ReturnAPI / Возвратные отгрузки (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/returns/company/fbs/info` | Количество возвратов FBS | — |
| `POST` | `/v1/return/giveout/is-enabled` | Проверить возможность получения возвратных отгрузок по штрихкоду | — |
| `POST` | `/v1/return/giveout/list` | Список возвратных отгрузок | — |
| `POST` | `/v1/return/giveout/info` | Информация о возвратной отгрузке | — |
| `POST` | `/v1/return/giveout/barcode` | Значение штрихкода для возвратных отгрузок | — |
| `POST` | `/v1/return/giveout/get-pdf` | Штрихкод для получения возвратной отгрузки в формате PDF | — |
| `POST` | `/v1/return/giveout/get-png` | Штрихкод для получения возвратной отгрузки в формате PNG | — |
| `POST` | `/v1/return/giveout/barcode-reset` | Сгенерировать новый штрихкод | — |

### ChatAPI / Чаты с покупателями (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/chat/send/file` | Отправить файл | — |
| `POST` | `/v3/chat/list` | Список чатов | — |
| `POST` | `/v3/chat/history` | История чата | — |

### SupplierAPI / Накладные (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/invoice/create-or-update` | Создать или изменить счёт-фактуру | — |
| `POST` | `/v1/invoice/file/upload` | Загрузка счёта-фактуры | — |
| `POST` | `/v2/invoice/get` | Получить информацию о счёте-фактуре | — |
| `POST` | `/v1/invoice/delete` | Удалить ссылку на счёт-фактуру | — |

### ReportAPI / Отчёты (13)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/report/info` | Информация об отчёте | — |
| `POST` | `/v1/report/list` | Список отчётов | — |
| `POST` | `/v1/report/products/create` | Отчёт по товарам | — |
| `POST` | `/v2/report/returns/create` | Отчёт о возвратах | — |
| `POST` | `/v1/report/postings/create` | Отчёт об отправлениях | — |
| `POST` | `/v1/finance/balance` | Получить отчёт о балансе | — |
| `POST` | `/v1/finance/cash-flow-statement/list` | Финансовый отчёт | — |
| `POST` | `/v1/report/discounted/create` | Отчёт об уценённых товарах | — |
| `POST` | `/v1/report/warehouse/stock` | Отчёт об остатках на FBS-складе | — |
| `POST` | `/v1/report/placement/by-products/create` | Получить отчёт о стоимости размещения по товарам | — |
| `POST` | `/v1/report/placement/by-supplies/create` | Получить отчёт о стоимости размещения по поставкам | — |
| `POST` | `/v1/report/marked-products-sales/create` | Сгенерировать отчёт по продажам товаров с маркировкой | — |
| `POST` | `/v1/report/realization/posting/create` | Получить позаказный отчёт о реализации товаров | — |

### AnalyticsAPI / Аналитические отчёты (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/analytics/stock_on_warehouses` | Отчёт по остаткам и товарам | — |
| `POST` | `/v1/analytics/turnover/stocks` | Оборачиваемость товара | — |
| `POST` | `/v1/analytics/stocks` | Получить аналитику по остаткам | — |

### FinanceAPI / Финансовые отчёты (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v2/finance/realization` | Отчёт о реализации товаров (версия 2) | — |
| `POST` | `/v1/finance/realization/posting` | Позаказный отчёт о реализации товаров | — |
| `POST` | `/v3/finance/transaction/list` | Список транзакций | — |
| `POST` | `/v3/finance/transaction/totals` | Суммы транзакций | — |
| `POST` | `/v1/finance/document-b2b-sales` | Реестр продаж юридическим лицам | — |
| `POST` | `/v1/finance/document-b2b-sales/json` | Реестр продаж юридическим лицам в JSON-формате | — |
| `POST` | `/v1/finance/mutual-settlement` | Отчёт о взаиморасчётах | — |
| `POST` | `/v1/finance/products/buyout` | Отчёт о выкупленных товарах | — |
| `POST` | `/v1/finance/compensation` | Отчёт о компенсациях | — |
| `POST` | `/v1/finance/decompensation` | Отчёт о декомпенсациях | — |

### Receipt / Чеки (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/receipts/get` | Получить чек в формате PDF | — |
| `POST` | `/v1/receipts/seller/list` | Получить список чеков продавца | — |
| `POST` | `/v1/receipts/upload` | Загрузить чек | — |

### SellerRating / Рейтинг продавца (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/rating/summary` | Получить информацию о текущих рейтингах продавца | — |
| `POST` | `/v1/rating/history` | Получить информацию о рейтингах продавца за период | — |
| `POST` | `/v1/rating/index/fbs/info` | Получить индекс ошибок FBS и rFBS | — |
| `POST` | `/v1/rating/index/fbs/posting/list` | Список отправлений, которые повлияли на индекс ошибок FBS и rFBS | — |

### Digital / Работа с цифровыми товарами (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/posting/digital/codes/upload` | Загрузить коды цифровых товаров для отправления | — |
| `POST` | `/v1/posting/digital/list` | Получить список отправлений | — |
| `POST` | `/v1/product/digital/stocks/import` | Обновить количество цифровых товаров | — |

### ReviewAPI / Работа с отзывами (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/review/comment/create` | Оставить комментарий на отзыв | — |
| `POST` | `/v1/review/comment/delete` | Удалить комментарий на отзыв | — |
| `POST` | `/v2/review/comment/delete` | Удалить комментарий на отзыв | — |
| `POST` | `/v1/review/comment/list` | Получить список комментариев на отзыв | — |
| `POST` | `/v1/review/change-status` | Изменить статус отзывов | — |
| `POST` | `/v2/review/change-status` | Изменить статус отзывов | — |
| `POST` | `/v1/review/count` | Количество отзывов по статусам | — |
| `POST` | `/v2/review/count` | Получить количество отзывов по статусам | — |
| `POST` | `/v1/review/info` | Получить информацию об отзыве | — |
| `POST` | `/v2/review/info` | Получить информацию по отзыву | — |
| `POST` | `/v1/review/list` | Получить список отзывов | — |
| `POST` | `/v2/review/list` | Получить список отзывов | да |

### Questions&Answers / Работа с вопросами и ответами (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/question/answer/create` | Создать ответ на вопрос | — |
| `POST` | `/v1/question/answer/delete` | Удалить ответ на вопрос | — |
| `POST` | `/v1/question/answer/list` | Список ответов на вопрос | — |
| `POST` | `/v1/question/change-status` | Изменить статус вопросов | — |
| `POST` | `/v1/question/count` | Количество вопросов по статусам | — |
| `POST` | `/v1/question/info` | Информация о вопросе | — |
| `POST` | `/v1/question/list` | Список вопросов | да |
| `POST` | `/v1/question/top-sku` | Товары с наибольшим количеством вопросов | — |

### BetaMethod / Прочие методы (25)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/analytics/manage/stocks` | Управление остатками | — |
| `POST` | `/v1/analytics/decommissioned-goods` | Получить отчёт о списанных товарах | — |
| `POST` | `/v1/analytics/category/comparison` | Получить информацию о сравнении категорий | — |
| `POST` | `/v1/removal/from-supply/list` | Отчёт по вывозу и утилизации с поставки FBO | — |
| `POST` | `/v1/removal/from-stock/list` | Отчёт по вывозу и утилизации со стока FBO | — |
| `POST` | `/v2/actions/discounts-task/list` | Получить список заявок на скидку | — |
| `POST` | `/v1/product/visibility/set` | Настроить видимость товара на витрине Ozon и Ozon Селект | — |
| `POST` | `/v2/posting/digital/list` | Получить список отправлений | — |
| `POST` | `/v1/finance/accrual/postings` | Получить начисления по отправлениям | — |
| `POST` | `/v1/finance/accrual/types` | Получить справочник начислений | да |
| `POST` | `/v1/finance/accrual/by-day` | Получить начисления за день | да |
| `POST` | `/v1/product/visibility/info` | Получить информацию о видимости товара | — |
| `POST` | `/v1/posting/fbp/get` | Получить информацию об отправлении по идентификатору | — |
| `POST` | `/v1/description-category/dependent-attributes` | Получить зависимые характеристики | — |
| `POST` | `/v1/description-category/dependent-attributes/values` | Получить возможные значения дочерней характеристики | — |
| `POST` | `/v1/analytics/local-sale/total` | Получить общую информацию о локальности продаж | — |
| `POST` | `/v1/analytics/local-sale/clusters-items/info` | Получить информацию о локальности продаж по кластерам | — |
| `POST` | `/v1/analytics/local-sale/items-clusters/info` | Получить информацию о локальности продаж товара по кластерам | — |
| `POST` | `/v1/warehouse/rfbs/return-point/list` | Получить список пунктов возврата для склада rFBS | — |
| `POST` | `/v1/supply-order/shipment-plan-compliance/get` | Получить информацию о выполнении плана отгрузок | — |
| `POST` | `/v1/return/box/get-by-barcode` | Получить информацию о возвратных коробках по штрихкоду с этикетки | — |
| `POST` | `/v1/product/mismatches/list` | Получить несоответствия характеристик товаров | — |
| `POST` | `/v1/report/finance/realization/list` | Получить список номеров отчётов о реализации товаров | — |
| `POST` | `/v1/report/finance/realization/number/create` | Получить идентификатор отчёта о реализации товаров по номеру | — |
| `POST` | `/v1/report/finance/realization/number/posting/create` | Получить идентификатор позаказного отчёта о реализации товаров по номеру | — |

### ProductMarking / Работа с маркировкой (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/product/marking/info/list` | Получить информацию о маркировке товаров | — |
| `POST` | `/v1/product/marking/gtin/add` | Добавить GTIN | — |
| `POST` | `/v1/product/marking/gtin/delete` | Удалить GTIN | — |

### SupplyOrderAPI / Работа с актами FBO (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/supply-order/act/summary/get` | Получить информацию об акте | — |
| `POST` | `/v1/supply-order/act/product/get` | Получить информацию о товарах в акте | — |
| `POST` | `/v1/supply-order/act/accept` | Согласовать акт | — |
| `POST` | `/v1/supply-order/act/accept/status` | Получить статус согласования акта | — |

### FBSWarehouseSetup / Создание FBS-складов и управление ими (17)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/warehouse/fbs/create/drop-off/list` | Получить список drop-off пунктов для создания склада | — |
| `POST` | `/v1/warehouse/fbs/update/drop-off/list` | Получить список drop-off пунктов для изменения информации склада | — |
| `POST` | `/v1/warehouse/fbs/create/drop-off/timeslot/list` | Получить список таймслотов для создания склада с отгрузкой drop-off | — |
| `POST` | `/v1/warehouse/fbs/update/drop-off/timeslot/list` | Получить список таймслотов для обновления склада с отгрузкой drop-off | — |
| `POST` | `/v1/warehouse/fbs/create/pick-up/timeslot/list` | Получить список таймслотов для создания склада с отгрузкой pick-up | — |
| `POST` | `/v1/warehouse/fbs/update/pick-up/timeslot/list` | Получить список таймслотов для обновления склада с отгрузкой pick-up | — |
| `POST` | `/v1/warehouse/fbs/create` | Создать склад | — |
| `POST` | `/v1/warehouse/fbs/update` | Обновить склад | — |
| `POST` | `/v1/warehouse/fbs/first-mile/update` | Обновить первую милю | — |
| `POST` | `/v1/warehouse/fbs/create/return-point/list` | Получить список пунктов возврата для создания склада | — |
| `POST` | `/v1/warehouse/fbs/update/return-point/list` | Получить список пунктов возврата для обновления склада | — |
| `POST` | `/v1/warehouse/fbs/return-mile/info` | Получить информацию о возвратной миле | — |
| `POST` | `/v1/warehouse/fbs/return-mile/check` | Проверить необходимость установки возвратной мили на склад | — |
| `POST` | `/v1/warehouse/fbs/pickup/courier/create` | Создать вызов курьера на забор отгрузки pick-up | — |
| `POST` | `/v1/warehouse/fbs/pickup/courier/cancel` | Отменить вызов курьера на забор отгрузки pick-up | — |
| `POST` | `/v1/warehouse/fbs/pickup/history/list` | Получить историю отгрузок курьерам | — |
| `POST` | `/v1/warehouse/fbs/pickup/planning/list` | Получить список складов для планирования отгрузок курьеру | — |

### rFBSWarehouseSetup / Создание складов rFBS Express и управление ими (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/warehouse/erfbs/aggregator/create` | Создать склад с методом доставки «Партнёры Ozon» | — |
| `POST` | `/v1/warehouse/erfbs/update` | Обновить склад | — |
| `POST` | `/v1/warehouse/erfbs/aggregator/delivery-method/update` | Обновить метод доставки «Партнёры Ozon» | — |
| `POST` | `/v1/warehouse/erfbs/non-integrated/create` | Создать склад с методом доставки «Вы или сторонняя служба» | — |
| `POST` | `/v1/warehouse/erfbs/non-integrated/delivery-method/update` | Обновить метод доставки «Вы или сторонняя служба» | — |
| `POST` | `/v1/warehouse/rfbs/pause` | Поставить rFBS-склад на паузу | — |
| `POST` | `/v1/warehouse/rfbs/unpause` | Снять rFBS-склад с паузы | — |

### SellerActions / Акции продавца (18)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/seller-actions/create/discount` | Создать акцию с механикой «Скидка» | — |
| `POST` | `/v1/seller-actions/create/discount-with-condition` | Создать акцию с механикой «Скидка от суммы заказа» | — |
| `POST` | `/v1/seller-actions/create/installment` | Создать акцию с механикой «Беспроцентная рассрочка» | — |
| `POST` | `/v1/seller-actions/create/multi-level-discount` | Создать акцию с механикой «Многоуровневая скидка от суммы» | — |
| `POST` | `/v1/seller-actions/create/voucher` | Создать акцию с механикой «Скидка по промокоду» | — |
| `POST` | `/v1/seller-actions/update/discount` | Обновить акцию с механикой «Скидка» | — |
| `POST` | `/v1/seller-actions/update/discount-with-condition` | Обновить акцию с механикой «Скидка от суммы заказа» | — |
| `POST` | `/v1/seller-actions/update/installment` | Обновить акцию с механикой «Беспроцентная рассрочка» | — |
| `POST` | `/v1/seller-actions/update/multi-level-discount` | Обновить акцию с механикой «Многоуровневая скидка от суммы» | — |
| `POST` | `/v1/seller-actions/update/voucher` | Обновить акцию с механикой «Скидка по промокоду» | — |
| `POST` | `/v1/seller-actions/products/add` | Добавить товары в акцию | — |
| `POST` | `/v1/seller-actions/products/candidates` | Получить список доступных для акции товаров | — |
| `POST` | `/v1/seller-actions/products/delete` | Удалить товары из акции | — |
| `POST` | `/v1/seller-actions/products/list` | Получить список участвующих в акции товаров | — |
| `POST` | `/v1/seller-actions/archive` | Перенести акцию в архив | — |
| `POST` | `/v1/seller-actions/change-activity` | Включить или выключить акцию | — |
| `POST` | `/v1/seller-actions/list` | Получить список акций | — |
| `POST` | `/v1/seller-actions/voucher/get` | Получить файл с промокодами в формате CSV | — |

### PromosBeta / Акции Ozon (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/actions/auto-add/products/list` | Получить список товаров из автодобавления в акцию | — |
| `POST` | `/v1/actions/auto-add/products/candidates` | Получить список доступных товаров для автодобавления в акцию | — |
| `POST` | `/v1/actions/auto-add/products/delete` | Удалить товары из автодобавления в акцию | — |
| `POST` | `/v1/actions/auto-add/products/update` | Добавить или обновить товары в автодобавлении в акцию | — |

### ReviewAPIBeta / Работа с инструментом «Сбор первых отзывов» (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/review/first-reviews-collection/planned-product/activate` | Запустить запланированный сбор отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/add` | Добавить товары в сбор отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/delete` | Удалить товары из сбора отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/list` | Получить список товаров, которые участвуют в сборе отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/list-detailed` | Получить информацию о товарах в сборе отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/repeat` | Повторить сбор отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/toggle` | Остановить или продолжить сбор отзывов | — |
| `POST` | `/v1/review/first-reviews-collection/product/update-target` | Изменить цель по отзывам | — |

### DraftDirectFBP / Работа с FBP-черновиками с доставкой direct (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/draft/direct/seller-dlv/create` | Создать черновик с доставкой силами продавца | — |
| `POST` | `/v1/fbp/draft/direct/seller-dlv/edit` | Обновить информацию о доставке силами продавца в черновике | — |
| `POST` | `/v1/fbp/draft/direct/timeslot/edit` | Отредактировать таймслот в черновике | — |
| `POST` | `/v1/fbp/draft/direct/timeslot/get` | Получить список таймслотов для прямой поставки | — |
| `POST` | `/v1/fbp/draft/direct/create` | Создать черновик заявки на поставку без указания способа доставки | — |
| `POST` | `/v1/fbp/draft/direct/delete` | Удалить черновик заявки на поставку | — |
| `POST` | `/v1/fbp/draft/direct/product/validate` | Проверить список товаров для склада партнёра | — |
| `POST` | `/v1/fbp/draft/direct/registrate` | Перевести черновик в действующую поставку | — |
| `POST` | `/v1/fbp/draft/direct/tpl-dlv/create` | Создать черновик заявки на доставку сторонней транспортной компанией | — |
| `POST` | `/v1/fbp/draft/direct/tpl-dlv/edit` | Редактировать черновик поставки со способом доставки сторонней транспортной компанией | — |

### DraftDropOffFBP / Работа с FBP-черновиками с доставкой drop-off (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/draft/drop-off/create` | Создать черновик для доставки в drop-off пункт | — |
| `POST` | `/v1/fbp/draft/drop-off/delete` | Удалить черновик для доставки в drop-off пункт | — |
| `POST` | `/v1/fbp/draft/drop-off/dlv/edit` | Отредактировать детали доставки для drop-off черновика | — |
| `POST` | `/v1/fbp/draft/drop-off/registrate` | Перевести черновик в действующую поставку | — |
| `POST` | `/v1/fbp/draft/drop-off/province/list` | Получить список провинций | — |
| `POST` | `/v1/fbp/draft/drop-off/point/list` | Получить список drop-off пунктов в провинции | — |
| `POST` | `/v1/fbp/draft/drop-off/point/timetable` | Получить расписание работы drop-off пункта | — |
| `POST` | `/v1/fbp/draft/drop-off/product/validate` | Проверить список товаров, которые склад партнёра может принять | — |

### OrderDirectFBP / Работа с FBP-поставками с доставкой direct (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/order/direct/cancel` | Отменить поставку | — |
| `POST` | `/v1/fbp/order/direct/seller-dlv/edit` | Обновить информацию о доставке силами продавца | — |
| `POST` | `/v1/fbp/order/direct/tpl-dlv/edit` | Обновить информацию о доставке сторонней транспортной компанией | — |
| `POST` | `/v1/fbp/order/direct/timeslot/edit` | Отредактировать таймслот в заявке на поставку | — |
| `POST` | `/v1/fbp/order/direct/timeslot/list` | Получить список таймслотов для поставки | — |

### DeliveryFBP / Работа с созданной поставкой FBP (11)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/act-from/create` | Сгенерировать акт приёмки | — |
| `POST` | `/v1/fbp/act-from/get` | Получить статус генерации акта приёмки | — |
| `POST` | `/v1/fbp/act-to/create` | Сгенерировать транспортную накладную | — |
| `POST` | `/v1/fbp/act-to/get` | Получить статус генерации транспортной накладной | — |
| `POST` | `/v1/fbp/archive/get` | Получить информацию о завершённой поставке | — |
| `POST` | `/v1/fbp/archive/list` | Получить список завершённых поставок | — |
| `POST` | `/v1/fbp/label/create` | Создать задание на генерацию этикеток | — |
| `POST` | `/v1/fbp/label/get` | Получить статус задания на генерацию этикеток | — |
| `POST` | `/v1/fbp/order/get` | Получить информацию о конкретной поставке | — |
| `POST` | `/v1/fbp/order/list` | Получить список поставок | — |
| `POST` | `/v1/posting/fbp/list` | Получить список отправлений | — |

### DraftPickupFBP / Работа с FBP-черновиками с доставкой pick-up (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/draft/pick-up/create` | Создать черновик заявки на pick-up поставку | — |
| `POST` | `/v1/fbp/draft/pick-up/delete` | Отменить черновик заявки на pick-up поставку | — |
| `POST` | `/v1/fbp/draft/pick-up/dlv/edit` | Изменить черновик заявки на pick-up поставку | — |
| `POST` | `/v1/fbp/draft/pick-up/product/validate` | Провалидировать список товаров для pick-up поставки | — |
| `POST` | `/v1/fbp/draft/pick-up/registrate` | Перевести черновик в действующую поставку | — |

### DeliveryFBPDraft / Работа с FBP-черновиками (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/warehouse/list` | Получить список партнёрских складов | — |
| `POST` | `/v1/fbp/draft/get` | Получить информацию о черновике поставки | — |
| `POST` | `/v1/fbp/draft/list` | Список черновиков поставки | — |

### OrderDropOffFBP / Работа с FBP-поставками с доставкой drop-off (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/order/drop-off/cancel` | Отменить поставку drop-off | — |
| `POST` | `/v1/fbp/order/drop-off/dlv/edit` | Отредактировать информацию о поставке на drop-off пункт | — |
| `POST` | `/v1/fbp/order/drop-off/timetable` | Получить график работы drop-off пункта | — |

### OrderPickupFBP / Работа с FBP-поставками с доставкой pick-up (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/fbp/order/pick-up/cancel` | Отменить pick-up поставку | — |
| `POST` | `/v1/fbp/order/pick-up/dlv/edit` | Изменить данные о точке забора | — |

### CarriageAPI / Работа с грузоместами FBS (13)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/carriage/container/create` | Создать грузоместо | — |
| `POST` | `/v1/carriage/container/fill` | Наполнить грузоместо отправлениями | — |
| `POST` | `/v1/carriage/container/approve` | Подтвердить состав грузоместа | — |
| `POST` | `/v1/carriage/container/place-into` | Разместить коробки на палете | — |
| `POST` | `/v1/carriage/container/remove-postings` | Убрать отправления из грузоместа | — |
| `POST` | `/v1/carriage/container/remove-from` | Убрать коробки с палеты | — |
| `POST` | `/v1/carriage/container/cancel` | Отменить грузоместо | — |
| `POST` | `/v1/carriage/container/list` | Получить список грузомест | — |
| `POST` | `/v1/carriage/container/get` | Получить информацию о грузоместах | — |
| `POST` | `/v1/carriage/container/status/get` | Получить статус грузомест FBS | — |
| `POST` | `/v1/carriage/container/task/info` | Получить статус задачи грузового места | — |
| `POST` | `/v1/carriage/container/document/get` | Получить документы по грузоместам — ТрН и лист отгрузки | — |
| `POST` | `/v1/carriage/container/label/get` | Получить этикетку по грузоместам | — |

### Premium / Premium-методы (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/chat/send/message` | Отправить сообщение | — |
| `POST` | `/v1/chat/start` | Создать новый чат | — |
| `POST` | `/v2/chat/read` | Отметить сообщения как прочитанные | — |
| `POST` | `/v1/analytics/data` | Данные аналитики | да |
| `POST` | `/v1/analytics/product-queries` | Получить информацию о запросах моих товаров | — |
| `POST` | `/v1/analytics/product-queries/details` | Получить детализацию запросов по товару | — |
| `POST` | `/v1/finance/realization/by-day` | Отчёт о реализации товаров за день | — |
| `POST` | `/v1/search-queries/text` | Получить список поисковых запросов по тексту | — |
| `POST` | `/v1/search-queries/top` | Получить список популярных поисковых запросов | да |
| `POST` | `/v1/product/prices/details` | Получить подробную информацию о ценах товаров | — |

### CancelReasonAPI / Причины отмены (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/cancel-reason/list` | Причины отмены отправлений | — |
| `POST` | `/v1/cancel-reason/list-by-order` | Причины отмены заказа | — |
| `POST` | `/v1/cancel-reason/list-by-posting` | Причины отмены отправления | — |

### DeliveryAPI / Доставка (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/delivery/check` | Проверить необходимость указания электронной почты покупателя | — |
| `POST` | `/v2/delivery/checkout` | Получить доступные варианты доставки | — |
| `POST` | `/v1/delivery/map` | Отрисовать точки на карте | — |
| `POST` | `/v1/delivery/point/info` | Получить информацию о точке самовывоза | — |
| `POST` | `/v1/delivery/point/list` | Получить список точек самовывоза | — |

### OrderAPI / Заказы (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/order/cancel` | Отменить заказ | — |
| `POST` | `/v1/order/cancel/check` | Проверить возможность отмены заказа | — |
| `POST` | `/v1/order/cancel/status` | Получить статус отмены заказа | — |
| `POST` | `/v2/order/create` | Создать заказ | — |
| `POST` | `/v1/order/code/get` | Получить код выдачи заказа | — |

### FboPostingAPI / Отправления (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/posting/cancel` | Отменить отправление из заказа | — |
| `POST` | `/v1/posting/cancel/status` | Проверить статус отмены отправления | — |
| `POST` | `/v1/posting/marks` | Получить маркировки экземпляров из отправления | — |

### Notification / Работа с пуш-уведомлениями (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/v1/notification/set` | Подключить URL-адрес для уведомлений | — |
| `POST` | `/v1/notification/update` | Изменить URL-адрес для уведомлений | — |
| `POST` | `/v1/notification/delete` | Удалить URL-адрес для уведомлений | — |
| `POST` | `/v1/notification/check` | Проверить URL-адрес для уведомлений | — |
| `POST` | `/v1/notification/enable` | Включить или выключить уведомления на URL-адрес | — |
| `POST` | `/v1/notification/list` | Получить информацию по подключённым URL-адресам | — |
| `POST` | `/v1/notification/push-type/list` | Получить типы пуш-уведомлений | — |

## 4. Полный каталог Ozon Performance API

### Campaign / Кампании и рекламируемые объекты (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/client/campaign` | Список кампаний | да |
| `GET` | `/api/client/campaign/{campaignId}/objects` | Список продвигаемых объектов в кампании | — |
| `GET` | `/api/client/limits/list` | Лимиты ставок для инструментов продвижения | — |
| `POST` | `/api/client/min/sku` | Минимальная ставка для товаров по SKU | — |
| `GET` | `/api/client/products_with_bonuses` | Список товаров с бонусами | — |

### Statistics / Статистика (17)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/statistics` | Статистика по кампании | да |
| `POST` | `/api/client/statistics/video` | Статистика по показам видеобаннера | — |
| `POST` | `/api/client/statistics/attribution` | Отчёт по заказам | — |
| `GET` | `/api/client/statistics/{UUID}` | Cтатус отчёта | — |
| `GET` | `/api/client/statistics/list` | Список отчётов, сгенерированных через интерфейс | — |
| `GET` | `/api/client/statistics/externallist` | Список отчётов, сгенерированных через API | — |
| `GET` | `/api/client/statistics/report` | Получить отчёты | — |
| `GET` | `/api/client/statistics/campaign/media` | Статистика по медийным кампаниям | — |
| `GET` | `/api/client/statistics/campaign/product` | Статистика по кампании Оплата за клик | — |
| `GET` | `/api/client/statistics/expense` | Статистика по расходу кампаний | — |
| `GET` | `/api/client/statistics/daily` | Дневная статистика по кампаниям | — |
| `POST` | `/api/client/statistic/orders/generate` | Получить отчёт по заказам в оплате за заказ — выбранные товары | — |
| `POST` | `/api/client/statistic/products/generate` | Получить отчёт по товарам в оплате за заказ — выбранные товары | — |
| `GET` | `/api/client/statistics/all_sku_promo/orders/generate` | Получить отчёт по заказам в оплате за заказ — все товары | — |
| `GET` | `/api/client/statistics/all_sku_promo/products/generate` | Получить отчёт по товарам в оплате за заказ — все товары | — |
| `POST` | `/api/client/statistics/phrases` | Отчёт по поисковым запросам | — |
| `POST` | `/api/client/statistics/products/sku` | Получить статистику по товарам в оплате за клик | — |

### Ad / Оплата за клик (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/campaign/cpc/v2/product` | Создать кампанию с оплатой за клики | — |
| `POST` | `/external/api/dynamic_budget` | Рассчитать минимальный бюджет кампании | — |

### Ad / Edit / Оплата за клик (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/campaign/{campaignId}/activate` | Активировать кампанию | — |
| `POST` | `/api/client/campaign/{campaignId}/deactivate` | Выключить кампанию | — |
| `PATCH` | `/api/client/campaign/{campaignId}` | Параметры кампании | — |

### Product / Товары в Оплате за клик (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/campaign/{campaignId}/products` | Добавить товары в кампанию | — |
| `PUT` | `/api/client/campaign/{campaignId}/products` | Обновить ставки товаров | — |
| `GET` | `/api/client/campaign/{campaignId}/v2/products` | Список товаров кампании | — |
| `POST` | `/api/client/campaign/{campaignId}/products/delete` | Удалить товары из кампании | — |
| `GET` | `/api/client/campaign/{campaignId}/products/bids/competitive` | Конкурентные ставки для товара | — |

### Search-Promo / Оплата за заказ (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/campaign/search_promo/v2/products` | Список товаров в продвижении в оплате за заказ | — |
| `POST` | `/api/client/search_promo/bids/recommendation` | Рекомендованные ставки для товаров | — |
| `POST` | `/api/client/campaign/search_promo/v2/bids/set` | Установить ставку на товар | — |
| `POST` | `/api/client/search_promo/get_cpo_min_bids` | Получить фиксированные ставки для товаров | — |
| `POST` | `/api/client/search_promo/product/enable` | Включить продвижение товара в оплате за заказ | — |
| `POST` | `/api/client/search_promo/product/disable` | Отключить продвижение товара в оплате за заказ | — |
| `POST` | `/api/client/campaign/search_promo/v2/bids/delete` | Удалить товар из продвижения в оплате за заказ | — |
| `GET` | `/api/client/campaign/all_sku_promo/activate` | Включить продвижение в оплате за заказ — все товары | — |
| `GET` | `/api/client/campaign/all_sku_promo/deactivate` | Выключить продвижение в оплате за заказ — все товары | — |
| `GET` | `/api/client/campaign/all_sku_promo/set_bid` | Установить ставку для продвижения в Оплате за заказ — все товары | — |
| `POST` | `/api/client/campaign/search_promo/carrots/enable` | Включить продвижение товаров в акции «Морковск» | — |
| `POST` | `/api/client/campaign/search_promo/carrots/disable` | Отключить продвижение товаров в акции «Морковск» | — |

### Vendor / Аналитика внешнего трафика (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/client/vendors/statistics` | Отчёт с аналитикой внешнего трафика | — |
| `GET` | `/api/client/vendors/statistics/list` | Список запрошенных отчётов с аналитикой внешнего трафика | — |
| `GET` | `/api/client/vendors/statistics/{UUID}` | Информация об отчёте по UUID | — |
| `GET` | `/api/client/organisation/vendor_tag` | Метка организации для внешних рекламных кампаний | — |

## 5. Полный каталог Wildberries API

Сгруппировано по официальным Swagger-разделам и тегам.

### Аналитика и данные

#### Воронка продаж (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/analytics/v3/sales-funnel/products` | Статистика карточек товаров за период | да |
| `POST` | `/api/analytics/v3/sales-funnel/products/history` | Статистика карточек товаров по дням | да |
| `POST` | `/api/analytics/v3/sales-funnel/grouped/history` | Статистика групп карточек товаров по дням | — |

#### Аналитика продавца CSV (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v2/nm-report/downloads` | Создать отчёт | — |
| `GET` | `/api/v2/nm-report/downloads` | Получить список отчётов | — |
| `POST` | `/api/v2/nm-report/downloads/retry` | Сгенерировать отчёт повторно | — |
| `GET` | `/api/v2/nm-report/downloads/file/{downloadId}` | Получить отчёт | — |

#### Поисковые запросы по вашим товарам (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v2/search-report/report` | Основная страница | — |
| `POST` | `/api/v2/search-report/table/groups` | Пагинация по группам | — |
| `POST` | `/api/v2/search-report/table/details` | Пагинация по товарам в группе | — |
| `POST` | `/api/v2/search-report/product/search-texts` | Поисковые запросы по товару | да |
| `POST` | `/api/v2/search-report/product/orders` | Заказы и позиции по поисковым запросам товара | — |

#### История остатков (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/analytics/v1/stocks-report/wb-warehouses` | Остатки на складах WB | да |
| `POST` | `/api/v2/stocks-report/products/groups` | Данные по группам | — |
| `POST` | `/api/v2/stocks-report/products/products` | Данные по товарам | — |
| `POST` | `/api/v2/stocks-report/products/sizes` | Данные по размерам | — |
| `POST` | `/api/v2/stocks-report/offices` | Данные по складам | — |

### Документы и бухгалтерия

#### Баланс (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/account/balance` | Получить баланс продавца | — |

#### Финансовые отчёты (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/finance/v1/sales-reports/list` | Список отчётов реализации | — |
| `POST` | `/api/finance/v1/sales-reports/detailed/{reportId}` | Детализации к отчётам реализации по ID отчётов | — |
| `POST` | `/api/finance/v1/sales-reports/detailed` | Детализации к отчётам реализации за период | да |
| `GET` | `/api/v5/supplier/reportDetailByPeriod` | Отчёт о продажах по реализации | — |
| `POST` | `/api/finance/v1/acquiring/list` | Список отчётов об издержках на приём платежей | — |
| `POST` | `/api/finance/v1/acquiring/detailed/{reportId}` | Детализации к отчётам об издержках на приём платежей по ID отчётов | — |
| `POST` | `/api/finance/v1/acquiring/detailed` | Детализации к отчётам об издержках на приём платежей за период | — |

#### Документы (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/documents/categories` | Категории документов | — |
| `GET` | `/api/v1/documents/list` | Список документов | — |
| `GET` | `/api/v1/documents/download` | Получить документ | — |
| `POST` | `/api/v1/documents/download/all` | Получить документы | — |

### Заказы DBS

#### Сборочные задания DBS (13)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/dbs/orders/new` | Получить список новых сборочных заданий | — |
| `GET` | `/api/v3/dbs/orders` | Получить информацию о завершенных сборочных заданиях | — |
| `POST` | `/api/v3/dbs/groups/info` | Получить информацию о платной доставке | — |
| `POST` | `/api/v3/dbs/orders/client` | Информация о покупателе | — |
| `POST` | `/api/marketplace/v3/dbs/orders/b2b/info` | Информация о покупателе B2B | — |
| `POST` | `/api/v3/dbs/orders/delivery-date` | Дата и время доставки | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/info` | Получить статусы сборочных заданий | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/cancel` | Отменить сборочные задания | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/confirm` | Перевести сборочные задания на сборку | — |
| `POST` | `/api/marketplace/v3/dbs/orders/stickers` | Получить стикеры для сборочных заданий с доставкой в ПВЗ | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/deliver` | Перевести сборочные задания в доставку | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/receive` | Сообщить о получении заказов | — |
| `POST` | `/api/marketplace/v3/dbs/orders/status/reject` | Сообщить об отказе от заказов | — |

#### Метаданные DBS (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/marketplace/v3/dbs/orders/meta/info` | Получить метаданные сборочных заданий | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/delete` | Удалить метаданные сборочных заданий | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/sgtin` | Закрепить коды маркировки за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/uin` | Закрепить УИН за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/imei` | Закрепить IMEI за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/gtin` | Закрепить GTIN за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/dbs/orders/meta/customs-declaration` | Закрепить за сборочными заданиями номер ГТД | — |

### Заказы DBW

#### Сборочные задания DBW (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/dbw/orders/new` | Получить список новых сборочных заданий | — |
| `GET` | `/api/v3/dbw/orders` | Получить информацию о завершенных сборочных заданиях | — |
| `POST` | `/api/v3/dbw/orders/delivery-date` | Дата и время доставки | — |
| `POST` | `/api/marketplace/v3/dbw/orders/client` | Информация о покупателе | — |
| `POST` | `/api/v3/dbw/orders/status` | Получить статусы сборочных заданий | — |
| `PATCH` | `/api/v3/dbw/orders/{orderId}/confirm` | Перевести на сборку | — |
| `POST` | `/api/v3/dbw/orders/stickers` | Получить стикеры сборочных заданий | — |
| `PATCH` | `/api/v3/dbw/orders/{orderId}/assemble` | Перевести в доставку | — |
| `POST` | `/api/v3/dbw/orders/courier` | Информация о курьере | — |
| `PATCH` | `/api/v3/dbw/orders/{orderId}/cancel` | Отменить сборочное задание | — |

#### Метаданные DBW (6)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/dbw/orders/{orderId}/meta` | Получить метаданные сборочного задания | — |
| `DELETE` | `/api/v3/dbw/orders/{orderId}/meta` | Удалить метаданные сборочного задания | — |
| `PUT` | `/api/v3/dbw/orders/{orderId}/meta/sgtin` | Закрепить за сборочным заданием код маркировки товара | — |
| `PUT` | `/api/v3/dbw/orders/{orderId}/meta/uin` | Закрепить за сборочным заданием УИН (уникальный идентификационный номер) | — |
| `PUT` | `/api/v3/dbw/orders/{orderId}/meta/imei` | Закрепить за сборочным заданием IMEI | — |
| `PUT` | `/api/v3/dbw/orders/{orderId}/meta/gtin` | Закрепить за сборочным заданием GTIN | — |

### Заказы FBS

#### Пропуска FBS (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/passes/offices` | Получить список складов, для которых требуется пропуск | — |
| `GET` | `/api/v3/passes` | Получить список пропусков | — |
| `POST` | `/api/v3/passes` | Создать пропуск | — |
| `PUT` | `/api/v3/passes/{passId}` | Обновить пропуск | — |
| `DELETE` | `/api/v3/passes/{passId}` | Удалить пропуск | — |

#### Сборочные задания FBS (9)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/orders/new` | Получить список новых сборочных заданий | — |
| `GET` | `/api/v3/orders` | Получить информацию о сборочных заданиях | — |
| `POST` | `/api/v3/orders/status` | Получить статусы сборочных заданий | — |
| `GET` | `/api/v3/supplies/orders/reshipment` | Получить все сборочные задания для повторной отгрузки | — |
| `PATCH` | `/api/v3/orders/{orderId}/cancel` | Отменить сборочное задание | — |
| `POST` | `/api/v3/orders/stickers` | Получить стикеры сборочных заданий | — |
| `POST` | `/api/v3/orders/stickers/cross-border` | Получить стикеры сборочных заданий трансграничных поставок | — |
| `POST` | `/api/v3/orders/status/history` | История статусов для сборочных заданий трансграничных поставок | — |
| `POST` | `/api/v3/orders/client` | Заказы с информацией по клиенту | — |

#### Метаданные FBS (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/marketplace/v3/orders/meta` | Получить метаданные сборочных заданий | — |
| `DELETE` | `/api/v3/orders/{orderId}/meta` | Удалить метаданные сборочного задания | — |
| `PUT` | `/api/v3/orders/{orderId}/meta/sgtin` | Закрепить за сборочным заданием код маркировки товара | — |
| `PUT` | `/api/v3/orders/{orderId}/meta/uin` | Закрепить за сборочным заданием УИН | — |
| `PUT` | `/api/v3/orders/{orderId}/meta/imei` | Закрепить за сборочным заданием IMEI | — |
| `PUT` | `/api/v3/orders/{orderId}/meta/gtin` | Закрепить за сборочным заданием GTIN | — |
| `PUT` | `/api/v3/orders/{orderId}/meta/expiration` | Закрепить за сборочным заданием срок годности товара | — |
| `PUT` | `/api/marketplace/v3/orders/{orderId}/meta/customs-declaration` | Закрепить за сборочным заданием номер ГТД | — |

#### Поставки FBS (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v3/supplies` | Создать новую поставку | — |
| `GET` | `/api/v3/supplies` | Получить список поставок | — |
| `PATCH` | `/api/marketplace/v3/supplies/{supplyId}/orders` | Добавить сборочные задания к поставке | — |
| `GET` | `/api/v3/supplies/{supplyId}` | Получить информацию о поставке | — |
| `DELETE` | `/api/v3/supplies/{supplyId}` | Удалить поставку | — |
| `GET` | `/api/marketplace/v3/supplies/{supplyId}/order-ids` | Получить ID сборочных заданий поставки | — |
| `PATCH` | `/api/v3/supplies/{supplyId}/deliver` | Передать поставку в доставку | — |
| `GET` | `/api/v3/supplies/{supplyId}/barcode` | Получить QR-код поставки | — |
| `GET` | `/api/v3/supplies/{supplyId}/trbx` | Получить список коробов поставки | — |
| `POST` | `/api/v3/supplies/{supplyId}/trbx` | Добавить короба к поставке | — |
| `DELETE` | `/api/v3/supplies/{supplyId}/trbx` | Удалить короба из поставки | — |
| `POST` | `/api/v3/supplies/{supplyId}/trbx/stickers` | Получить стикеры коробов поставки | — |

### Заказы Самовывоз

#### Сборочные задания Самовывоз (16)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/click-collect/orders/new` | Получить список новых сборочных заданий | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/confirm` | Перевести сборочные задания на сборку | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/prepare` | Сообщить, что сборочные задания готовы к выдаче | — |
| `PATCH` | `/api/v3/click-collect/orders/{orderId}/confirm` | Перевести на сборку | — |
| `PATCH` | `/api/v3/click-collect/orders/{orderId}/prepare` | Сообщить, что сборочное задание готово к выдаче | — |
| `POST` | `/api/v3/click-collect/orders/client` | Информация о покупателе | — |
| `POST` | `/api/v3/click-collect/orders/client/identity` | Проверить, что заказ принадлежит покупателю | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/receive` | Сообщить, что заказы приняты покупателями | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/reject` | Сообщить об отказе от заказов | — |
| `PATCH` | `/api/v3/click-collect/orders/{orderId}/receive` | Сообщить, что заказ принят покупателем | — |
| `PATCH` | `/api/v3/click-collect/orders/{orderId}/reject` | Сообщить, что покупатель отказался от заказа | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/info` | Получить статусы сборочных заданий | — |
| `POST` | `/api/v3/click-collect/orders/status` | Получить статусы сборочных заданий | — |
| `GET` | `/api/v3/click-collect/orders` | Получить информацию о завершённых сборочных заданиях | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/status/cancel` | Отменить сборочные задания | — |
| `PATCH` | `/api/v3/click-collect/orders/{orderId}/cancel` | Отменить сборочное задание | — |

#### Метаданные Самовывоз (12)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/info` | Получить метаданные сборочных заданий | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/delete` | Удалить метаданные сборочных заданий | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/sgtin` | Закрепить коды маркировки товара за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/uin` | Закрепить УИН за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/imei` | Закрепить IMEI за сборочными заданиями | — |
| `POST` | `/api/marketplace/v3/click-collect/orders/meta/gtin` | Закрепить GTIN за сборочными заданиями | — |
| `GET` | `/api/v3/click-collect/orders/{orderId}/meta` | Получить метаданные сборочного задания | — |
| `DELETE` | `/api/v3/click-collect/orders/{orderId}/meta` | Удалить метаданные сборочного задания | — |
| `PUT` | `/api/v3/click-collect/orders/{orderId}/meta/sgtin` | Закрепить за сборочным заданием код маркировки товара | — |
| `PUT` | `/api/v3/click-collect/orders/{orderId}/meta/uin` | Закрепить за сборочным заданием УИН (уникальный идентификационный номер) | — |
| `PUT` | `/api/v3/click-collect/orders/{orderId}/meta/imei` | Закрепить за сборочным заданием IMEI | — |
| `PUT` | `/api/v3/click-collect/orders/{orderId}/meta/gtin` | Закрепить за сборочным заданием GTIN | — |

### Маркетинг и продвижение

#### Кампании (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/adv/v1/promotion/count` | Списки кампаний | да |
| `GET` | `/api/advert/v2/adverts` | Информация о кампаниях | — |

#### Создание кампаний (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/advert/v1/bids/min` | Минимальные ставки для карточек товаров | — |
| `POST` | `/adv/v2/seacat/save-ad` | Создать кампанию | — |
| `GET` | `/adv/v1/supplier/subjects` | Предметы для кампаний | — |
| `POST` | `/adv/v2/supplier/nms` | Карточки товаров для кампаний | — |

#### Управление кампаниями (9)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/adv/v0/delete` | Удаление кампании | — |
| `POST` | `/adv/v0/rename` | Переименование кампании | — |
| `GET` | `/adv/v0/start` | Запуск кампании | — |
| `GET` | `/adv/v0/pause` | Пауза кампании | — |
| `GET` | `/adv/v0/stop` | Завершение кампании | — |
| `PUT` | `/adv/v0/auction/placements` | Изменение мест размещения в кампаниях с ручной ставкой | — |
| `PATCH` | `/api/advert/v1/bids` | Изменение ставок в кампаниях | — |
| `PATCH` | `/adv/v0/auction/nms` | Изменение списка карточек товаров в кампаниях | — |
| `GET` | `/api/advert/v0/bids/recommendations` | Рекомендуемые ставки для карточек товаров и поисковых кластеров | — |

#### Финансы (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/adv/v1/balance` | Баланс | — |
| `GET` | `/adv/v1/budget` | Бюджет кампании | — |
| `POST` | `/adv/v1/budget/deposit` | Пополнение бюджета кампании | — |
| `GET` | `/adv/v1/upd` | Получение истории затрат | — |
| `GET` | `/adv/v1/payments` | Получение истории пополнений счёта | — |

#### Статистика (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/adv/v0/normquery/stats` | Статистика поисковых кластеров | — |
| `GET` | `/adv/v3/fullstats` | Статистика кампаний | да |
| `POST` | `/adv/v1/stats` | Статистика медиакампаний | — |
| `POST` | `/adv/v1/normquery/stats` | Статистика по поисковым кластерам с детализацией по дням | — |

#### Поисковые кластеры (6)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/adv/v0/normquery/get-bids` | Список ставок поисковых кластеров | — |
| `POST` | `/adv/v0/normquery/bids` | Установить ставки для поисковых кластеров | — |
| `DELETE` | `/adv/v0/normquery/bids` | Удалить ставки поисковых кластеров | — |
| `POST` | `/adv/v0/normquery/get-minus` | Список минус-фраз кампаний | — |
| `POST` | `/adv/v0/normquery/set-minus` | Установка и удаление минус-фраз | — |
| `POST` | `/adv/v0/normquery/list` | Списки активных и неактивных поисковых кластеров | — |

#### Медиа (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/adv/v1/count` | Количество медиакампаний | — |
| `GET` | `/adv/v1/adverts` | Список медиакампаний | — |
| `GET` | `/adv/v1/advert` | Информация о медиакампании | — |

#### Календарь акций (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/calendar/promotions` | Список акций | — |
| `GET` | `/api/v1/calendar/promotions/details` | Детальная информация об акциях | — |
| `GET` | `/api/v1/calendar/promotions/nomenclatures` | Список товаров для участия в акции | — |
| `POST` | `/api/v1/calendar/promotions/upload` | Добавить товар в акцию | — |

### Общее

#### Проверка подключения к WB API (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/ping` | Проверка подключения | да |

#### API новостей (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/communications/v2/news` | Получение новостей портала продавцов | — |

#### Информация о продавце (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/seller-info` | Получить информацию о продавце | — |
| `GET` | `/api/common/v1/rating` | Получить рейтинг продавца | — |
| `GET` | `/api/common/v1/subscriptions` | Получить информацию о подписке Джем | — |

#### Управление пользователями продавца (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v1/invite` | Создать приглашение для нового пользователя | — |
| `GET` | `/api/v1/users` | Получить список активных или приглашённых пользователей продавца | — |
| `PUT` | `/api/v1/users/access` | Изменить права доступа пользователей | — |
| `DELETE` | `/api/v1/user` | Удалить пользователя | — |

### Общение с покупателями

#### Вопросы (6)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/new-feedbacks-questions` | Непросмотренные отзывы и вопросы | — |
| `GET` | `/api/v1/questions/count-unanswered` | Неотвеченные вопросы | — |
| `GET` | `/api/v1/questions/count` | Количество вопросов | — |
| `GET` | `/api/v1/questions` | Список вопросов | да |
| `PATCH` | `/api/v1/questions` | Работа с вопросами | да |
| `GET` | `/api/v1/question` | Получить вопрос по ID | — |

#### Отзывы (8)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/feedbacks/count-unanswered` | Необработанные отзывы | — |
| `GET` | `/api/v1/feedbacks/count` | Количество отзывов | — |
| `GET` | `/api/v1/feedbacks` | Список отзывов | да |
| `POST` | `/api/v1/feedbacks/answer` | Ответить на отзыв | — |
| `PATCH` | `/api/v1/feedbacks/answer` | Отредактировать ответ на отзыв | — |
| `POST` | `/api/v1/feedbacks/order/return` | Возврат товара по ID отзыва | — |
| `GET` | `/api/v1/feedback` | Получить отзыв по ID | — |
| `GET` | `/api/v1/feedbacks/archive` | Список архивных отзывов | — |

#### Закреплённые отзывы (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/feedbacks/v1/pins` | Список закреплённых и откреплённых отзывов | — |
| `POST` | `/api/feedbacks/v1/pins` | Закрепить отзывы | — |
| `DELETE` | `/api/feedbacks/v1/pins` | Открепить отзывы | — |
| `GET` | `/api/feedbacks/v1/pins/count` | Количество закреплённых и откреплённых отзывов | — |
| `GET` | `/api/feedbacks/v1/pins/limits` | Лимиты закреплённых отзывов | — |

#### Чат с покупателями (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/seller/chats` | Список чатов | — |
| `GET` | `/api/v1/seller/events` | События чатов | — |
| `POST` | `/api/v1/seller/message` | Отправить сообщение | — |
| `GET` | `/api/v1/seller/download/{id}` | Получить файл из сообщения | — |

#### Возвраты покупателями (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/claims` | Заявки покупателей на возврат | — |
| `PATCH` | `/api/v1/claim` | Ответ на заявку покупателя | — |

### Отчёты

#### Основные отчёты (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/supplier/stocks` | Склады | — |
| `GET` | `/api/v1/supplier/orders` | Заказы | да |
| `GET` | `/api/v1/supplier/sales` | Продажи | да |

#### Отчёт о товарах c обязательной маркировкой (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v1/analytics/excise-report` | Получить отчёт | — |

#### Отчёт об остатках на складах (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/warehouse_remains` | Создать отчёт | — |
| `GET` | `/api/v1/warehouse_remains/tasks/{task_id}/status` | Проверить статус | — |
| `GET` | `/api/v1/warehouse_remains/tasks/{task_id}/download` | Получить отчёт | — |

#### Отчёты об удержаниях (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/analytics/v1/measurement-penalties` | Удержания за занижение габаритов упаковки | — |
| `GET` | `/api/analytics/v1/warehouse-measurements` | Замеры склада | — |
| `GET` | `/api/analytics/v1/deductions` | Подмены и неверные вложения | — |
| `GET` | `/api/v1/analytics/antifraud-details` | Самовыкупы | — |
| `GET` | `/api/v1/analytics/goods-labeling` | Маркировка товара | — |

#### Операции при приёмке (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/acceptance_report` | Создать отчёт | — |
| `GET` | `/api/v1/acceptance_report/tasks/{task_id}/status` | Проверить статус | — |
| `GET` | `/api/v1/acceptance_report/tasks/{task_id}/download` | Получить отчёт | — |

#### Платное хранение (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/paid_storage` | Создать отчёт | — |
| `GET` | `/api/v1/paid_storage/tasks/{task_id}/status` | Проверить статус | — |
| `GET` | `/api/v1/paid_storage/tasks/{task_id}/download` | Получить отчёт | — |

#### Продажи по регионам (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/analytics/region-sale` | Получить отчёт | — |

#### Доля бренда в продажах (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/analytics/brand-share/brands` | Бренды продавца | — |
| `GET` | `/api/v1/analytics/brand-share/parent-subjects` | Родительские категории бренда | — |
| `GET` | `/api/v1/analytics/brand-share` | Получить отчёт | — |

#### Скрытые товары (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/analytics/banned-products/blocked` | Заблокированные карточки | — |
| `GET` | `/api/v1/analytics/banned-products/shadowed` | Скрытые из каталога | — |

#### Отчёт о возвратах и перемещении товаров (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/analytics/goods-return` | Получить отчёт | — |

### Поставки FBW

#### Информация для формирования поставок (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v1/acceptance/options` | Опции приёмки | — |
| `GET` | `/api/v1/warehouses` | Список складов | — |
| `GET` | `/api/v1/transit-tariffs` | Транзитные направления | — |

#### Информация о поставках (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v1/supplies` | Список поставок | да |
| `GET` | `/api/v1/supplies/{ID}` | Детали поставки | да |
| `GET` | `/api/v1/supplies/{ID}/goods` | Товары поставки | да |
| `GET` | `/api/v1/supplies/{ID}/package` | Упаковка поставки | да |

### Работа с товарами

#### Категории, предметы и характеристики (10)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/content/v2/object/parent/all` | Родительские категории товаров | — |
| `GET` | `/content/v2/object/all` | Список предметов | — |
| `GET` | `/content/v2/object/charcs/{subjectId}` | Характеристики предмета | — |
| `GET` | `/content/v2/directory/colors` | Цвет | — |
| `GET` | `/content/v2/directory/kinds` | Пол | — |
| `GET` | `/content/v2/directory/countries` | Страна производства | — |
| `GET` | `/content/v2/directory/seasons` | Сезон | — |
| `GET` | `/content/v2/directory/vat` | Ставка НДС | — |
| `GET` | `/content/v2/directory/tnved` | ТНВЭД-код | — |
| `GET` | `/api/content/v1/brands` | Бренды | — |

#### Ярлыки (5)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/content/v2/tags` | Список ярлыков | — |
| `POST` | `/content/v2/tag` | Создание ярлыка | — |
| `PATCH` | `/content/v2/tag/{id}` | Изменение ярлыка | — |
| `DELETE` | `/content/v2/tag/{id}` | Удаление ярлыка | — |
| `POST` | `/content/v2/tag/nomenclature/link` | Управление ярлыками в карточке товара | — |

#### Карточки товаров (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/content/v2/get/cards/list` | Список карточек товаров | да |
| `POST` | `/content/v2/cards/error/list` | Список несозданных карточек товаров с ошибками | — |
| `POST` | `/content/v2/cards/update` | Редактирование карточек товаров | — |
| `POST` | `/content/v2/cards/moveNm` | Объединение и разъединение карточек товаров | — |
| `POST` | `/content/v2/cards/delete/trash` | Перенос карточек товаров в корзину | — |
| `POST` | `/content/v2/cards/recover` | Восстановление карточек товаров из корзины | — |
| `POST` | `/content/v2/get/cards/trash` | Список карточек товаров в корзине | — |

#### Создание карточек товаров (4)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/content/v2/cards/limits` | Лимиты карточек товаров | — |
| `POST` | `/content/v2/barcodes` | Генерация баркодов | — |
| `POST` | `/content/v2/cards/upload` | Создание карточек товаров | — |
| `POST` | `/content/v2/cards/upload/add` | Создание карточек товаров с присоединением | — |

#### Медиафайлы (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/content/v3/media/file` | Загрузить медиафайл | — |
| `POST` | `/content/v3/media/save` | Загрузить медиафайлы по ссылкам | — |

#### Цены и скидки (11)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `POST` | `/api/v2/upload/task` | Установить цены и скидки | — |
| `POST` | `/api/v2/upload/task/size` | Установить цены для размеров | — |
| `POST` | `/api/v2/upload/task/club-discount` | Установить скидки WB Клуба | — |
| `GET` | `/api/v2/history/tasks` | Состояние обработанной загрузки | — |
| `GET` | `/api/v2/history/goods/task` | Детализация обработанной загрузки | — |
| `GET` | `/api/v2/buffer/tasks` | Состояние необработанной загрузки | — |
| `GET` | `/api/v2/buffer/goods/task` | Детализация необработанной загрузки | — |
| `GET` | `/api/v2/list/goods/filter` | Получить товары с ценами | да |
| `POST` | `/api/v2/list/goods/filter` | Получить товары с ценами по артикулам | да |
| `GET` | `/api/v2/list/goods/size/nm` | Получить размеры товара с ценами | — |
| `GET` | `/api/v2/quarantine/goods` | Получить товары в карантине | — |

#### Остатки на складах продавца (3)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `PUT` | `/api/v3/stocks/{warehouseId}` | Обновить остатки товаров | — |
| `DELETE` | `/api/v3/stocks/{warehouseId}` | Удалить остатки товаров | — |
| `POST` | `/api/v3/stocks/{warehouseId}` | Получить остатки товаров | — |

#### Склады продавца (7)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v3/offices` | Получить список складов WB | — |
| `GET` | `/api/v3/warehouses` | Получить список складов продавца | — |
| `POST` | `/api/v3/warehouses` | Создать склад продавца | — |
| `PUT` | `/api/v3/warehouses/{warehouseId}` | Обновить склад продавца | — |
| `DELETE` | `/api/v3/warehouses/{warehouseId}` | Удалить склад продавца | — |
| `GET` | `/api/v3/dbw/warehouses/{warehouseId}/contacts` | Список контактов | — |
| `PUT` | `/api/v3/dbw/warehouses/{warehouseId}/contacts` | Обновить список контактов | — |

### Тарифы

#### Комиссии (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/tariffs/commission` | Комиссия по категориям товаров | — |

#### Тарифы на остаток (2)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/tariffs/box` | Тарифы для коробов | — |
| `GET` | `/api/v1/tariffs/pallet` | Тарифы для монопаллет | — |

#### Тарифы на поставку (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/tariffs/v1/acceptance/coefficients` | Тарифы на поставку | — |

#### Стоимость возврата продавцу (1)

| Метод | Путь | Название в API | Используется |
|---|---|---|---|
| `GET` | `/api/v1/tariffs/return` | Тарифы на возврат | — |

