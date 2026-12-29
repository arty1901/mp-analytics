# MP Analytics — веб-приложение (Telegram Mini App)

Angular 22 Mini App для аналитики продавца на Wildberries и Ozon. Полное
описание системы, возможностей и запуск всего стека — в
[корневом README](../README.md).

## Что внутри

- «Сводка», хаб из девяти дашбордов, «Отчёты», «Настройки», себестоимость
  (`/costs`) и ИИ-чат;
- адаптивная вёрстка: мобильная и планшетная раскладка с нижней навигацией,
  широкоэкранная — с боковой навигацией (`≥1024px`);
- тема Telegram (`--tg-theme-*`, `themeChanged`), `BackButton`, safe area,
  deep-link через `start_param`;
- дизайн-система аналитических данных: трёхслойные токены
  (`design-tokens.json` → `src/design-tokens.css`), светлая/тёмная тема,
  единые KPI, таблицы, статусы, алерты и графики
  ([docs/design-system.md](../docs/design-system.md));
- dev-вход вне Telegram через `POST /api/v1/auth/dev` в development-сборке;
  production-сборка сохраняет строгую проверку `initData` и заглушку вне
  Telegram.

## Требования

- Node.js 24.15+ (см. `.nvmrc` в корне);
- npm;
- для полного стека — Docker Engine/Desktop с Docker Compose.

## Запуск

Рекомендуемый способ — поднять весь стек из корня репозитория:

```bash
./scripts/dev-up.sh
./scripts/seed-demo.sh   # опционально: демо-данные WB/Ozon за 30 дней
```

Приложение откроется на `http://localhost:4200`, API — на
`http://localhost:5080`. В development-сборке полный интерфейс открывается
вне Telegram автоматически.

Ручной запуск только фронтенда (API должен работать на
`http://localhost:5080`):

```bash
npm ci
npm start
```

Dev-сервер доступен на `http://localhost:4200`; запросы `/api` и `/health`
проксируются на API через `proxy.conf.json`.

## Сборка и проверки

```bash
npm run tokens:generate   # обновить src/design-tokens.css из design-tokens.json
npm run lint
npm run format:check
npm test -- --watch=false
npm run build
```

Production-сборка использует `environment.production.ts` (`devAuth: false`),
строгую проверку Telegram `initData` и заглушку вне Telegram.

## Структура

```
src/app/
  layout/shell/      shell, адаптивная навигация, BackButton
  features/          summary, dashboards, reports, settings, costs, ai
  shared/            переиспользуемые компоненты и пайпы
  core/              auth, API-сервисы, Telegram, тема
src/design-tokens.css  сгенерированные CSS-переменные токенов
src/styles.scss        глобальные аналитические компоненты
design-tokens.json     primitive → semantic → component (источник правды)
scripts/               generate-tokens.cjs (npm run tokens:generate)
```

Дизайн-система — [docs/design-system.md](../docs/design-system.md),
спецификация — [docs/PLAN.md](../docs/PLAN.md), архитектурные решения —
[docs/adr/](../docs/adr/).
