# ADR 0016 — Автоматический dev-вход и полный интерфейс вне Telegram в Development

- Статус: Принято
- Дата: 2026-12-28
- Опирается на: ADR 0003, ADR 0007
- Затрагивает: `docs/PLAN.md` (FR-1.6, история версий 1.6), `web/angular.json`,
  `web/Dockerfile`, `compose.yaml`

## Контекст

В Development Mini App при запуске вне Telegram показывала заглушку «Откройте
приложение через Telegram», а `AuthService` и `authGuard` требовали непустой
`Telegram.WebApp.initData` и прохождения проверки Telegram-подписи, `auth_date`
и allowlist. Для локальной разработки это неудобно: чтобы увидеть полный
интерфейс, приходилось запускать браузерный harness с реальным
Development-ботом и генерировать валидный `initData`.

При этом Production должен сохранять строгую проверку `initData`, allowlist и
недоступность `/api/v1/auth/dev`. Правила валидации доменных форм и фильтров
при локальной разработке отключать не требуется.

## Решение

- **Environment-флаг фронтенда.** Добавлены
  `web/src/environments/environment.ts` (`production: false, devAuth: true`) и
  `web/src/environments/environment.production.ts` (`production: true,
  devAuth: false`). В `web/angular.json` production-конфигурация заменяет
  `environment.ts` на `environment.production.ts` через `fileReplacements`.
- **Injection token `DEV_AUTH_ENABLED`.** Значение по умолчанию берётся из
  `environment.devAuth`; unit-тесты могут явно переопределять его, чтобы
  проверять оба режима.
- **App и `authGuard`.** Если `DEV_AUTH_ENABLED` включён, вне Telegram
  показывается полный `<router-outlet />`, а guard не блокирует маршруты по
  признаку `isMiniApp`. В production-режиме поведение прежнее: заглушка вне
  Telegram и `false` из guard.
- **`AuthService`.** В development-режиме `signIn()` и `reauthenticate()`
  отправляют `POST /api/v1/auth/dev` (пустое тело) вместо
  `POST /api/v1/auth/telegram` с `initData`. Это игнорирует проверку наличия
  Telegram, подписи `initData`, `auth_date` и allowlist на фронтенде; бэкенд
  выдаёт JWT для Development-пользователя `Dev:AllowlistUsername` (по
  умолчанию `dev`) и пишет аудит `auth.dev.succeeded`. При 401 интерцептор
  так же тихо переавторизуется через `/auth/dev`. В production-режиме
  используется только `/auth/telegram`.
- **Сборка.** `web/Dockerfile` принимает build arg
  `ANGULAR_CONFIGURATION=production` и запускает
  `npm run build -- --configuration ${ANGULAR_CONFIGURATION}`. Локальный
  `compose.yaml` передаёт `development`, поэтому контейнер `web` раздаёт
  dev-сборку; `deploy/compose.prod.yaml` и `npm run build` по умолчанию
  собирают production-сборку с `devAuth: false`. Эндпоинт `/api/v1/auth/dev`
  в Production не регистрируется (ADR 0003). Development-конфигурация также
  использует отдельный `src/index.development.html` без синхронного внешнего
  скрипта `telegram.org`, чтобы локальный запуск не блокировался, если
  telegram.org недоступен; production `index.html` с Telegram SDK не изменён.
- **Проверка.** Unit-тесты `App`, `AuthService`, `authGuard` и
  `authInterceptor` покрывают оба режима; development-сборка проверена на
  отсутствие inline-скриптов (CSP не ослабляется). Браузерный harness
  `scripts/mini-app-dev-harness.js` остаётся опциональным для имитации темы,
  `BackButton` и `start_param`.

## Последствия

- В Development (`npm start` и `compose.yaml`) полный интерфейс открывается
  сразу, без Telegram и без ручной генерации `initData`; сессия по-прежнему
  получает JWT и хранит его в памяти.
- Production-сборка и production-стек не меняют поведение: `devAuth` выключен
  на этапе сборки, `/auth/dev` отсутствует на бэкенде, заглушка вне Telegram
  сохраняется.
- Отключение bypass возможно только пересборкой с production-конфигурацией
  Angular; query-параметры, `localStorage` и прочие runtime-переключатели не
  используются.
- Утверждение из `docs/tasks/sprint-4.md` «`/auth/dev` фронтендом не
  используется» заменено в части Development-сборки; сама sprint-спецификация
  не переписывается.
- В dev-сборке доступны source maps и отсутствует оптимизация; она
  предназначена только для локального стека и не должна публиковаться в
  Production.
