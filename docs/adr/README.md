# Architecture Decision Records

ADR фиксируют значимые архитектурные и технологические решения. Формат
основан на [ADR](https://adr.github.io/): статус, контекст, решение,
последствия.

| № | Решение | Статус |
|---|---|---|
| [0001](0001-repository-and-stack.md) | Монорепозиторий и технологический стек | Принято |
| [0002](0002-local-s3-emulator.md) | Локальный S3-эмулятор: Silo вместо MinIO | Принято |
| [0003](0003-telegram-auth-and-allowlist.md) | Аутентификация Mini App: initData, allowlist и JWT | Принято |
| [0004](0004-wb-connector-and-sync.md) | Коннектор Wildberries, синхронизация и mock-режим | Принято |
| [0005](0005-ozon-connector-catalog-and-cogs.md) | Коннектор Ozon, единый каталог WB+Ozon и COGS-модель | Принято |
| [0006](0006-metrics-reports-s3-bot.md) | Семантический слой метрик, XLSX-отчёты в S3 и Telegram-бот | Принято |
| [0007](0007-mini-app-v1.md) | Telegram Mini App v1: auth-поток, тема и экраны | Принято |
| [0008](0008-review-hardening.md) | Усиление безопасности и производительности по итогам ревью | Принято |
| [0009](0009-dashboards-assortment-stocks-ads.md) | Дашборды ассортимента, стоков и рекламы | Принято |
| [0010](0010-ai-v1.md) | ИИ-слой v1: tool calling, guardrails и граница отзывов/воронки | Принято |
| [0011](0011-dashboards-alerts-costs.md) | Дашборды спринта 7, алерты и импорт себестоимости | Принято |
| [0012](0012-docker-compose-full-stack.md) | Полный стек в Docker Compose и оптимизированная сборка образов | Принято |
| [0013](0013-production-backup-security-v1.md) | Production-деплой, бэкапы и security-усиление v1.0 | Принято |
| [0014](0014-high-review-hardening.md) | Исправления High-находок повторного ревью v1.0 и семантика мультиаккаунтности | Принято |
| [0015](0015-remaining-review-hardening.md) | Устранение оставшихся Medium/Low-замечаний ревью v1.0 и формат дат | Принято |
| [0016](0016-dev-auth-bypass.md) | Автоматический dev-вход и полный интерфейс вне Telegram в Development | Принято |
| [0017](0017-widescreen-layout.md) | Широкоэкранная адаптивная компоновка Mini App | Принято |
| [0018](0018-design-system.md) | Дизайн-система аналитических экранов | Принято |
| [0019](0019-analytics-workspace.md) | Analytics Workspace v2: оболочка, маршруты и настройки | Принято |
| [0020](0020-multi-user-workspaces.md) | Мультипользовательские рабочие пространства, роли и конвертное шифрование ключей | Принято |
| [0021](0021-live-marketplace-api-alignment.md) | Приведение live-клиентов WB и Ozon к актуальным API и лимитам | Принято |
| [0022](0022-selective-sync-and-api-restrictions.md) | Выборочная синхронизация блоков и каталог ограничений API | Принято |

Новые ADR создаются со следующим свободным номером. Решение, изменяющее
предыдущее, не редактирует его, а ссылается на него и получает статус
«Заменяет ADR N».
