# ADR 0012 — Полный стек в Docker Compose и оптимизированная сборка образов

- Статус: Принято
- Дата: 2026-12-27
- Опирается на: ADR 0001, ADR 0002, ADR 0006

## Контекст

В `docs/PLAN.md` (8.4) локальный Docker Compose описывал только
инфраструктуру — PostgreSQL и Silo, а API и Angular запускались на хосте.
Для демонстрации и запуска «одной командой» нужно, чтобы `docker compose`
поднимал весь продукт: базу, S3, backend API и frontend Mini App. При этом
сборка должна быть быстрой и воспроизводимой: многоступенчатые образы,
кэширование зависимостей и слоёв, минимальный runtime без исходников и
`node_modules`, а также корректные presigned-ссылки на S3 из браузера, когда
API обращается к хранилищу по внутреннему имени контейнера.

## Решение

### Состав compose

- В `compose.yaml` добавлены сервисы `api` и `web`; все четыре сервиса
  (`postgres`, `s3`, `api`, `web`) входят в профиль по умолчанию и запускаются
  командой `docker compose up --build -d --wait` (или `./scripts/dev-up.sh`).
- Публикация портов только на `127.0.0.1`: `web` — `${WEB_PORT:-4200}:8080`,
  `api` — `${API_PORT:-5080}:8080`, PostgreSQL — `5432`, S3 API/консоль —
  `9000`/`9001`. Внутри сети API обращается к PostgreSQL по `postgres:5432` и
  к S3 по `http://s3:9000`, web проксирует `/api/`, `/health` и `/openapi/`
  на `api:8080`.
- `api` ждёт healthy `postgres` и `s3`; `web` ждёт healthy `api`. Healthcheck
  API проверяет `/health` (включая БД), healthcheck web — `/nginx-health`.
  `init: true` и `stop_grace_period: 30s` обеспечивают корректную остановку.
- По умолчанию используется `ASPNETCORE_ENVIRONMENT=Development` с
  dev-заглушками секретов и mock-режимами WB/Ozon/ИИ, чтобы локальный стек
  запускался без `.env`. Все значения переопределяются переменными окружения
  (см. `.env.example`); для Production нужно задать `Production`, реальные
  секреты и `Live`-режимы. В репозиторий попадают только явно помеченные
  dev-заглушки.
- `scripts/dev-up.sh` собирает и запускает полный стек и печатает адреса;
  `scripts/dev-down.sh` останавливает его. Для ручной разработки без
  контейнеров можно поднять только инфраструктуру:
  `docker compose up -d --wait postgres s3`, а API и `ng serve` запускать на
  хосте как раньше.

### Оптимизация сборки

- **Backend** (`backend/Dockerfile`): многоступенчатая сборка
  `mcr.microsoft.com/dotnet/sdk:10.0-alpine` → `mcr.microsoft.com/dotnet/aspnet:10.0-alpine`.
  Сначала копируются только `Directory.Build.props`, `Directory.Packages.props`
  и шесть `.csproj`, затем выполняется `dotnet restore` с BuildKit cache-mount
  для NuGet-пакетов; только после этого копируется исходный код и делается
  `dotnet publish -c Release --no-restore` без apphost и debug-символов.
  Runtime содержит только опубликованные файлы, `tzdata` (для
  `Europe/Moscow`) и `icu-libs`, работает под непривилегированным `$APP_UID`,
  `DOTNET_EnableDiagnostics=0` и слушает порт 8080.
- **Frontend** (`web/Dockerfile`): сборка на `node:24.15.0-alpine` (версия из
  `.nvmrc`): слой `npm ci --no-audit --no-fund` кэшируется отдельно от
  исходников, npm-кэш монтируется через BuildKit cache-mount; production-сборка
  Angular копируется в `nginx:1.29-alpine`. В runtime нет Node.js и
  `node_modules`; nginx раздаёт статику с gzip, кэшированием хешированных
  ассетов и `no-cache` для `index.html`.
- Корневой `.dockerignore` исключает VCS, тесты, `bin`/`obj`, `node_modules`,
  `dist`, `.angular`, спецификации, документацию и скрипты — контекст сборки
  минимален, а слои не пересобираются от изменений, не влияющих на образ.
- CI-job `Compose stack` проверяет `docker compose config`, собирает образы,
  поднимает полный стек и выполняет smoke-проверки API и web.

### Presigned-ссылки S3

- Добавлена опция `Storage:PublicEndpoint`. API использует `Storage:Endpoint`
  (`http://s3:9000`) для серверных операций, а подписанные URL генерирует
  отдельным S3-клиентом на публичный адрес (`S3_PUBLIC_ENDPOINT`, локально
  `http://localhost:9000`), иначе — на `Storage:Endpoint`. Подпись SigV4
  считается по тому же host, который получит браузер.
- Пустой `PublicEndpoint` сохраняет прежнее поведение (один endpoint);
  некорректный URL отклоняется валидацией опций.

## Последствия

- `docker compose up --build -d --wait` поднимает веб-приложение на
  `http://localhost:4200` и API на `http://localhost:5080`; `seed-demo.sh`
  продолжает работать через API на хосте.
- Для presigned-ссылок при смене `S3_API_PORT` или публикации S3 по другому
  адресу нужно задать `S3_PUBLIC_ENDPOINT`; в Production это должен быть
  внешний адрес S3 или прокси.
- Compose по умолчанию предназначен для локальной разработки/демонстрации:
  dev-заглушки секретов и Development-режим недопустимы в Production; для
  Production потребуются реальные секреты и отдельная конфигурация TLS/Caddy.
  Публичный HTTPS-туннель и CSP для Telegram iframe по-прежнему вне объёма.
- CI теперь тратит время на сборку и запуск образов, зато ловит поломки
  Dockerfile’ов, compose-зависимостей, healthcheck’ов и прокси nginx до merge.
