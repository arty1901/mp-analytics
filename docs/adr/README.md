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

Новые ADR создаются со следующим свободным номером. Решение, изменяющее
предыдущее, не редактирует его, а ссылается на него и получает статус
«Заменяет ADR N».
