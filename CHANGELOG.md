# Changelog

Все значимые изменения проекта. Формат — [Keep a Changelog](https://keepachangelog.com/ru/1.1.0/).

## [Unreleased]

### Added

- Bootstrap монорепозитория: `.gitignore`, `.editorconfig`, `global.json`,
  локальный `dotnet-ef`, README, AGENTS.md, CHANGELOG и ADR.
- Локальная инфраструктура: PostgreSQL 17 и S3-совместимое хранилище Silo в
  `compose.yaml`, скрипты `scripts/dev-up.sh` и `scripts/dev-down.sh`.
- План спринта 0 — `docs/tasks/sprint-0.md`.
- Backend: solution из проектов `Api`, `Core`, `Infrastructure`, `Ai`, `Jobs`,
  `Contracts` и тестовых проектов; health-check `/health` и OpenAPI
  `/openapi/v1.json`; структурированные JSON-логи консоли.
- PostgreSQL/EF Core: контекст данных и миграция `InitialCreate` с таблицей
  `allowed_users`, уникальными индексами и concurrency token для
  `telegram_user_id`.
- Авторизация Mini App: валидация Telegram `initData` (включая `signature`),
  привязка allowlist по `username`/`telegram_user_id`, JWT на 1 час,
  эндпоинты `/api/v1/auth/telegram`, `/api/v1/auth/dev` (только Development)
  и `/api/v1/me`; dev-seed пользователя в Development.
- Angular 22 Mini App: определение Telegram, `ready()`/`expand()`, заглушка
  вне Telegram, маршрут «Сводка», Angular Material, hash-роутинг, прокси
  `/api` и `/health`, unit-тесты на Vitest, ESLint и Prettier.
- CI (`.github/workflows/ci.yml`): backend (build, tests, format), frontend
  (lint, format, tests, build), валидация `compose.yaml`; Dependabot для
  NuGet, npm и GitHub Actions.
- ADR 0001 (стек и структура), ADR 0002 (локальный S3), ADR 0003
  (аутентификация и allowlist).

### Changed

- Локальное S3-хранилище — Silo вместо MinIO (ADR 0002); `docs/PLAN.md`
  обновлён до версии 1.1.

### Security

- Проверка `initData` с constant-time сравнением HMAC, ограничением возраста
  `auth_date` и кодом ответа 401/403 без раскрытия деталей.
- JWT-ключ в Production обязателен и задаётся через окружение; в Development
  используется эфемерный ключ; `initData`, токены и персональные данные не
  логируются.
- Зафиксированы `Microsoft.Bcl.Cryptography` 10.0.16 (устранение
  high-severity advisory в транзитивной зависимости) и
  `Microsoft.EntityFrameworkCore.Relational` 10.0.16 (согласование версий).
