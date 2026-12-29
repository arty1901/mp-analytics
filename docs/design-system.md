# Дизайн-система MP Analytics

Дизайн-система для аналитических экранов Telegram Mini App: сводка, девять
дашбордов, отчёты, себестоимость, настройки и ИИ-чат. Решение зафиксировано в
[ADR 0018](adr/0018-design-system.md).

## 1. Назначение и принципы

Направление — **data-dense dashboard**: плотная аналитическая подача с
app-shell навигацией, таблицами, KPI и графиками. Плотность — 8/10: на экране
много показателей, но у каждого есть понятная иерархия, единица измерения и
контекст.

Принципы:

1. **Числа первым делом.** KPI и таблицы — главные элементы экрана. Для чисел
   используется `font-variant-numeric: tabular-nums`, чтобы цифры не «прыгали»
   при сравнении строк и периодов.
2. **Иерархия поверх декора.** Заголовок страницы → заголовок секции → карточка
   → подпись. Карточки отделяются тонкой рамкой и фоном, а не тяжёлыми тенями.
3. **Плотность без тесноты.** Компактные отступы стола (8–12px), но
   минимальная интерактивная область — 44×44px и минимальный кегль 12px.
4. **Цвет — семантика, не украшение.** Синий — действие и фокус, зелёный —
   успех, янтарный — предупреждение/выполняется, красный — ошибка/критично.
   Статус всегда дублируется текстом, а не только цветом.
5. **Доступность по умолчанию.** Контраст текста ≥ 4.5:1, элементов управления
   ≥ 3:1, видимый фокус `2px` с отступом `2px`, touch-target ≥ 44px,
   `prefers-reduced-motion` уважается.
6. **Одна система для светлой, тёмной и Telegram-темы.** Компоненты
   используют только семантические и компонентные токены; светлая/тёмная тема
   переключается через `color-scheme`/`light-dark()`, Telegram — через
   `--tg-theme-*` поверх семантического слоя.
7. **Состояния обязательны.** У загрузки, пустого состояния, ошибки, hover,
   focus, disabled и active есть явное оформление.

## 2. Файлы и рабочий процесс

```
web/design-tokens.json        источник правды: primitive → semantic → component
web/scripts/generate-tokens.cjs  генератор CSS-переменных (без зависимостей)
web/src/design-tokens.css     сгенерированные CSS-переменные (не редактировать вручную)
web/src/styles.scss           глобальные аналитические компоненты и bridge --app-*
web/src/app/**/*.scss         компонентные стили только через var(--token)
```

`web/src/design-tokens.css` подключается в `angular.json` **до**
`src/styles.scss`. Любое изменение токенов:

```bash
cd web
npm run tokens:generate
npm run format:check
npm run lint
npm test -- --watch=false
npm run build
```

Сгенерированный файл коммитится вместе с `design-tokens.json`. Ручная правка
`src/design-tokens.css` запрещена: при следующей генерации изменения
потеряются.

### Слои токенов

| Слой | Префикс | Кто использует | Пример |
|---|---|---|---|
| Primitive | `--primitive-*` | только semantic/component | `--primitive-color-blue-600`, `--primitive-spacing-3` |
| Semantic | `--color-*`, `--space-*`, `--type-*`, `--layout-*`, `--size-*`, `--motion-*`, `--z-*`, `--opacity-*` | компоненты и страницы | `--color-surface`, `--type-page-title`, `--layout-reading-max` |
| Component | `--button-*`, `--input-*`, `--card-*`, `--kpi-*`, `--table-*`, `--badge-*`, `--alert-*`, `--nav-*`, `--chip-*`, `--link-*`, `--ai-*`, `--chart-*`, `--focus-*` | конкретный компонент | `--kpi-padding`, `--table-row-hover-solid-bg` |

Правило: в `styles.scss` и компонентных SCSS не должно быть hex/rgb-цветов и
размерных литералов (кроме `1px`/`2px` рамок и media-query брейкпоинтов).
Компоненты не используют primitive-токены напрямую — только semantic и
component.

## 3. Цветовая система

Полные шкалы лежат в `web/design-tokens.json` (`primitive.color`). Ключевые
семантические цвета:

| Токен | Назначение | Светлая | Тёмная |
|---|---|---|---|
| `--color-canvas` | фон страницы | `#F6F8FB` | `#080D16` |
| `--color-surface` | карточки, поля ввода, таблицы | `#FFFFFF` | `#0F172A` |
| `--color-surface-muted` | приглушённые поверхности | `#ECF1F7` | `#151D2B` |
| `--color-text` | основной текст | `#0F172A` | `#ECF1F7` |
| `--color-text-muted` | подписи, hint, второстепенный текст | mix `#64748B`/текст | mix `#8C9CB1`/текст |
| `--color-border` | рамки карточек, таблиц, разделители | mix 18% текста | mix 18% текста |
| `--color-border-strong` | рамки полей и контролов | mix 48% текста | mix 48% текста |
| `--color-accent` | действие, активная навигация, фокус | `#005CBB` | `#93C5FD` |
| `--color-accent-fg` | текст на accent | `#FFFFFF` | `#080D16` |
| `--color-accent-soft` | мягкая заливка (чипы, активный пункт) | 14% accent | 14% accent |
| `--color-success` | успех, прибыль, доставлено | `#15633C` | `#5FD08F` |
| `--color-warning` | предупреждение, «выполняется» | `#92400E` | `#FBBF24` |
| `--color-danger` | ошибка, удаление, критично | `#B42318` | `#FFB4AB` |
| `--color-info` | информация, «в очереди» | `#005CBB` | `#8CBAFF` |
| `--color-focus-ring` | кольцо фокуса | `var(--color-accent)` | `var(--color-accent)` |

`--color-*-soft` вычисляются как `color-mix(in srgb, var(--color-*) 14%,
transparent)`. Это автоматически даёт корректную подложку и в светлой, и в
тёмной теме.

Telegram-переменные имеют приоритет над fallback-значениями:

- `--tg-theme-bg-color` → `--color-canvas`;
- `--tg-theme-section-bg-color` / `--tg-theme-secondary-bg-color` →
  `--color-surface`;
- `--tg-theme-text-color` → `--color-text`, `--color-header-fg`;
- `--tg-theme-hint-color` → основа `--color-text-muted` (смешивается с
  основным текстом, чтобы повысить контраст);
- `--tg-theme-button-color` / `--tg-theme-button-text-color` →
  `--color-accent` / `--color-accent-fg`;
- `--tg-theme-header-bg-color` / `--tg-theme-bottom-bar-bg-color` →
  `--color-header` / `--color-bottom-nav`;
- `--tg-theme-destructive-text-color` → `--color-danger`.

### Палитра графиков

Серии графиков заданы семантическими токенами `--color-chart-series-1…6` и
поддерживают светлую/тёмную тему:

| Серия | Токен | Светлая | Тёмная |
|---|---|---|---|
| 1 (синий) | `--color-chart-series-1` | `#2563EB` | `#60A5FA` |
| 2 (зелёный) | `--color-chart-series-2` | `#047857` | `#34D399` |
| 3 (янтарный) | `--color-chart-series-3` | `#B45309` | `#FBBF24` |
| 4 (фиолетовый) | `--color-chart-series-4` | `#7C3AED` | `#C084FC` |
| 5 (оранжевый) | `--color-chart-series-5` | `#C2410C` | `#FB923C` |
| 6 (красный) | `--color-chart-series-6` | `#DC2626` | `#F87171` |

Дополнительно: `--color-chart-grid`, `--color-chart-tooltip-bg`,
`--color-chart-tooltip-fg`.

Правила визуализации:

- порядок серий фиксирован: blue → green → amber → purple → orange → red;
- не более шести серий на одном линейном графике; для больших наборов —
  агрегировать или использовать несколько графиков;
- цвет не является единственным носителем смысла: у графика есть подписи
  серий, tooltip и доступная таблица значений (реализована в `LineChart`);
- сетка и оси — приглушённые (`--color-chart-grid`, `--color-text-muted`),
  данные — насыщеннее сетки;
- анимация графика отключена; при `prefers-reduced-motion` отключаются все
  переходы.

## 4. Типографика

Шрифт — системный стек Roboto/SF/Segoe UI/Arial (без внешних шрифтов: CSP и
офлайн-режим Mini App не требуют загрузки веб-шрифтов). Для чисел и кода
предусмотрен моно-стек `--primitive-font-family-mono`.

| Токен | Размер / вес / интерлиньяж | Назначение |
|---|---|---|
| `--type-brand` | 18px / 700 / 1.2 | бренд в мобильной/планшетной шапке |
| `--type-brand-wide` | 20px / 700 / 1.2 | бренд в desktop-шапке |
| `--type-page-title` | 28px / 600 / 1.2 | `h1` страниц и заголовки хабов |
| `--type-headline-small` | 24px / 600 / 1.35 | заголовок заглушки вне Telegram |
| `--type-section-title` | 18px / 600 / 1.35 | `h2` секций и заголовки карточек (`h2/h3[mat-card-title]`) |
| `--type-card-title` | 16px / 600 / 1.35 | заголовки ссылок хабов |
| `--type-subtitle` | 14px / 600 / 1.35 | период отчёта, акценты в строках |
| `--type-body` | 14px / 400 / 1.5 | основной текст |
| `--type-body-lg` | 16px / 400 / 1.5 | крупные поля ввода/сообщения |
| `--type-body-sm` | 12px / 400 / 1.5 | подсказки, метаданные, предупреждения |
| `--type-footnote` | 12px / 400 / 1.35 | компактные сноски |
| `--type-label` | 14px / 500 / 1.35 | подписи контролов, навигация |
| `--type-label-sm` | 12px / 500 / 1.35 | подписи полей, мелкие кнопки |
| `--type-table` | 12px / 400 / 1.35 | ячейки таблиц |
| `--type-table-header` | 12px / 500 / 1.35 | заголовки столбцов |
| `--type-kpi-label` | 12px / 500 / 1.35 | подпись KPI |
| `--type-kpi-value` | 22px / 700 / 1.2 | значение KPI |
| `--type-kpi-sub` | 12px / 400 / 1.5 | изменение/пояснение KPI |
| `--type-badge` | 12px / 500 / 1.25 | бейджи и статусы |
| `--type-button` | 14px / 500 / 1.25 | кнопки и skip-link |

Правила: заголовки страниц переносятся через `text-wrap: balance`;
числовые KPI и таблицы используют `tabular-nums`; KPI-значения на desktop
масштабируются container query `clamp(1.125rem, 10.5cqi, 1.375rem)` и не
разрываются переносом. Минимальный размер текста — 12px.

## 5. Отступы, плотность и раскладка

База — шкала 4px (`--space-0-5` = 2px … `--space-25` = 100px). Основные
семантические размеры:

| Токен | Значение | Назначение |
|---|---|---|
| `--layout-page-gap` / `--layout-page-gap-wide` | 16px / 20px | вертикальный ритм страницы (mobile / ≥1024px) |
| `--layout-content-max` | 840px | ширина контента mobile/tablet |
| `--layout-content-wide-max` | 1440px | ширина контента desktop |
| `--layout-content-narrow-max` | 1120px | ширина экрана «Отчёты» |
| `--layout-ai-max` | 900px | ширина ИИ-чата |
| `--layout-reading-max` | 72ch | длина поясняющего текста |
| `--layout-header-height` / `--layout-sidebar-width` | 56px / 240px | app-shell desktop |
| `--layout-gutter` / `--layout-gutter-wide` | 16px / `clamp(24px, 3vw, 48px)` | горизонтальные отступы |
| `--size-touch-target` | 44px | минимальная интерактивная область |
| `--table-cell-padding-y/x` | 8px / 10px | плотность таблиц mobile |
| `--table-cell-padding-wide-y/x` | 10px / 12px | плотность таблиц desktop |
| `--table-cell-padding-compact-x` | 10px | компактная таблица себестоимости 1440–1599px |

Плотность меняется через component-токены (`--kpi-padding`,
`--table-cell-padding-*`, `--ai-form-padding`), а не через переопределение
примитивов. Брейкпоинты: 340px, 420px, 480px, 600px, 1024px, 1200px,
1440–1599px. Они остаются литеральными в `@media`, потому что CSS-переменные
нельзя использовать в условиях медиа-запросов.

Сетки:

- KPI: `auto-fit`/`minmax(--layout-grid-kpi-min*, 1fr)`; на 480px — 2
  колонки, на 601–1439px сводка — 3, на ≤340px — 1; «Финансы» с 7 KPI
  используют `.dashboard-kpi-grid--seven`: 4 колонки с 601px, 2 колонки и
  последняя карточка на всю ширину на 341–600px;
- фильтры: `minmax(--layout-grid-filter-min, var(--layout-filter-field-max))`
  (поле до 20rem/320px), с 1024px — flex-строка с переносом;
- хаб дашбордов: `minmax(--layout-grid-links-min, 1fr)`; с 601px — 3
  колонки (9 карточек без orphan-строки), на 341–600px последняя карточка
  занимает всю ширину;
- «Настройки» и «Себестоимость» с 1200px — две колонки.

## 6. Радиусы, тени, движение, слои

| Токен | Значение | Где |
|---|---|---|
| `--primitive-radius-xs/sm/md/lg/xl/full` | 4/8/10/12/16/999px | иконки, поля, панели, карточки, бейджи |
| `--primitive-shadow-none/xs/sm/md` | без тени / 1px / 2px / 8px | карточки по умолчанию без тени, hover ссылок — `sm` |
| `--motion-duration-fast/normal/slow` | 120/160/240ms | переходы цвета/рамки/тени |
| `--motion-easing-standard/out` | `cubic-bezier(0.2, 0, 0, 1)` / `(0, 0, 0.2, 1)` | единая кривая |
| `--z-sticky` / `--z-skip-link` | 10 / 100 | шапка, навигация / skip-link |
| `--opacity-disabled` | 0.5 | disabled-состояния |

Карточки в data-dense интерфейсе опираются на рамку и фон, а не на тень.
Тени допустимы у интерактивных ссылок-карточек при hover/focus. Анимации
короткие (120–160ms) и отключаются при `prefers-reduced-motion: reduce`.

## 7. Компоненты

### Кнопки

База — Angular Material (`mat-flat-button`, `mat-stroked-button`), поверх
которой заданы component-токены:

- primary: `--button-primary-bg/fg`, hover — `--button-primary-hover-bg`;
- outline: `--button-outline-fg/border`, hover-подложка —
  `--button-outline-hover-bg`;
- destructive: `--button-danger-bg/fg/border` (отдельный класс
  `.destructive-button`), hover/active у filled — `--button-danger-hover-bg` /
  `--button-danger-active-bg`, hover у outlined — `--color-danger-soft`;
- минимальная высота — `--button-min-height` (44px).

Состояния: disabled — `opacity: var(--opacity-disabled)` и без hover-эффектов;
focus-visible — `2px` кольцо `--focus-ring-color` с отступом `2px`; loading —
текст/спиннер внутри кнопки без изменения ширины.

### Поля ввода, select, date

| Состояние | Оформление |
|---|---|
| default | `--input-bg`, `1px solid var(--input-border)`, radius `--input-radius`, min-height 44px, 16px font |
| hover | `--input-hover-border` |
| focus-visible | `--input-focus-border` + focus ring 2px |
| error | `--input-error-border` / текст `--color-danger` + `aria-invalid` в разметке |
| disabled | `--opacity-disabled`, без hover |

Все поля имеют видимый `<label>`; placeholder — только подсказка, не замена
подписи. Шрифт 16px предотвращает автозум iOS. Общие токены: `--input-*`.

Загрузка файлов не показывает браузерный `input[type=file]`: используется
локализованная кнопка `.costs-file-picker` («Выбрать файл» / «Выбрать другой
файл») и скрытый нативный input, а имя выбранного файла выводится рядом.
Группы полей с секретами (токены, API-ключи) обёрнуты в `<form>` с
`type="submit"`, `novalidate`, `autocomplete="new-password"` и username-полем
для password-менеджеров; `Enter` отправляет форму без перезагрузки страницы.

### Карточки и KPI

- база: `--card-bg`, `--card-fg`, `--card-border`, `--card-radius`,
  `--card-padding`, `--card-shadow`; Material-карточки получают те же токены
  через `--mat-card-*`-переменные;
- интерактивная карточка (хаб дашбордов): hover/focus — рамка
  `--card-border-hover`, фон `--card-hover-bg`, тень `--card-shadow-hover`;
- KPI-карточка: `--kpi-bg/border/radius/padding`, вертикальный ритм
  `--kpi-gap`; подпись `--type-kpi-label` + `--kpi-label-fg`, значение —
  `--type-kpi-value` + `--kpi-value-fg`, изменение — `--type-kpi-sub` +
  `--kpi-sub-fg`. На мобильных ≤480px используются компактные
  `--kpi-padding-compact` и `--kpi-value-size-compact`, на desktop — container
  query `--kpi-value-size-wide`.

### Таблицы

Общие токены `--table-*` применяются к `dashboard-table`, `summary-table`,
`ai-table`:

- заголовок: фон `--table-header-bg`, текст `--table-header-fg`,
  `--type-table-header` с `letter-spacing: 0.02em`;
- ячейки: `--type-table`, `tabular-nums`, padding из
  `--table-cell-padding-*`, разделитель `--table-border`;
- числовые столбцы выровнены вправо, первый столбец — влево и закреплён
  (`position: sticky`, фон `--table-sticky-bg`, тень-разделитель);
- hover строки — `--table-row-hover-solid-bg` (непрозрачный, чтобы
  закреплённая ячейка не просвечивала);
- горизонтальная прокрутка — контейнер с `tabindex="0"` и видимым focus-ring;
  подсказка `table-scroll-hint`/`dashboard-table-hint` показывается
  `ScrollHintDirective` только при фактическом переполнении по ширине
  (`scrollWidth > clientWidth + 1`) на любой ширине экрана;
- пояснения к импорту себестоимости используют `.costs-import-hint` и видны
  на всех ширинах независимо от подсказок прокрутки таблиц;
- у таблиц есть `caption`/`scope`; пустые значения — «—», а не пустая ячейка.

### Бейджи, статусы, severity

| Токен | Смысл |
|---|---|
| `--badge-neutral-bg/fg` | нейтральный бейдж, активный фильтр, контекст ИИ |
| `--badge-info-bg/fg` | «в очереди», информационный статус |
| `--badge-warning-bg/fg` | «выполняется», предупреждение, резервный ответ |
| `--badge-success-bg/fg` | «готово», доставлено |
| `--badge-danger-bg/fg` | «ошибка», критичный алерт |
| `--badge-muted-bg/fg` | «истёк», неактуально |

Форма: `--badge-radius` (pill), `--badge-padding-y/x`, `--type-badge`.
Минимальная высота контекстного бейджа — `--size-context-badge-min`.
Статус всегда содержит текст; цвет — вспомогательный признак.

### Уведомления и алерты

Используют `--alert-radius`, `--alert-padding`, `--alert-font` и пары
`--alert-{warning,danger,success,info}-bg/fg/border`. Предупреждения
(`.dashboard-warning`, `.summary-warning`, `.report-delivery-error`) — мягкая
янтарная подложка + рамка, ошибки — красная рамка/текст, успех —
`--color-success`. Ошибки полей — `.field-error`/`--color-danger` рядом с
полем; общие ошибки экрана — карточка с `role="alert"` и кнопкой повтора.

### Фильтры, чипы и период

- группа фильтров — flex/grid с `--space-*` и горизонтальной раскладкой с
  1024px;
- чип активного фильтра и кнопка-переключатель — `--chip-*`: pill-радиус,
  min-height 44px, фон `--color-accent-soft`, hover — `--color-accent-soft-hover`,
  активная рамка — `--color-accent`;
- селектор периода переиспользует `--chip-*` и `--input-*`; активный пресет
  получает `--chip-active-bg/fg/border`, hover неактивного — более мягкий
  `--chip-hover-bg` (без подмены активного состояния), поля даты —
  `box-sizing: border-box` и `aria-label` «Дата начала»/«Дата окончания»,
  ошибка диапазона — `--color-danger` и отдельная строка под контролами;
- SKU-фильтр применяется по Enter или при потере фокуса; под полем есть
  подсказка `.filter-hint`, связанная через `aria-describedby`.

### Навигация и app shell

- mobile (< 1024px): липкая шапка, контент до 840px, липкая нижняя навигация
  с 5 пунктами; минимальная высота пункта — 44px;
- desktop (≥ 1024px): CSS Grid `header header / nav main`, шапка 56px, боковая
  навигация 240px, контент до 1440px; пункт — 48px, активный пункт получает
  `--nav-item-active-bg/fg` и `font-weight: 600`;
- на ≤420px подписи навигации переходят на `--type-badge` (12px);
- hover/focus/active разделены; активный пункт дублируется `aria-current="page"`.

Токены: `--nav-header-bg/fg`, `--nav-bg`, `--nav-border`, `--nav-item-*`,
`--nav-header-height`, `--nav-sidebar-width`, `--nav-transition`.

### ИИ-чат

- сообщение пользователя: `--ai-user-bg/fg`, скругление
  `--ai-message-radius`, «хвост» `--ai-message-tail-radius`;
- ответ ассистента: `--ai-assistant-bg/fg/border`; текст с переносами,
  таблица — на общих `--table-*` с горизонтальным скроллом;
- форма: `--ai-assistant-bg`, `--ai-form-radius`, `--ai-form-padding`; поле —
  `--input-*` с `min-height: --ai-input-min-height` (72px);
- бейджи «Из кэша» / «Резервный ответ» — neutral/warning badge; ошибка —
  `--alert-danger-bg` и `role="alert"`.

### Графики

- высота — `--chart-height` (260px);
- пустое состояние — `--chart-empty-fg` / `--type-body`;
- цвета, сетка и tooltip — из `--color-chart-*`;
- runtime-резолв: `LineChart` читает CSS-переменные через probe-элемент и
  `normalizeCssColor`, поэтому `light-dark()` и `var()`-цепочки корректно
  превращаются в `rgb(...)` для Canvas; ключи серий в TS (`#2563eb` и т. д.)
  остаются публичным входом компонента и маппятся на
  `--app-chart-*` → `--color-chart-series-*`.

## 8. Темы, Telegram и совместимость

- **Светлая/тёмная тема** выбирается `color-scheme: light dark` на `html`;
  `TelegramService.applyTheme()` и `html[data-theme='light'|'dark']` управляют
  `color-scheme`, а `light-dark()` в семантических токенах — значениями. Вне
  Telegram `TelegramService` слушает `matchMedia('(prefers-color-scheme: dark)')`
  и обновляет сигнал `colorScheme`, поэтому `LineChart` перерисовывает canvas
  при живой смене системной темы.
- **Telegram-тема** приходит через `--tg-theme-*` (см. раздел 3) и имеет
  приоритет над `light-dark()` для фона, поверхности, текста, шапки, нижней
  панели, accent и destructive-цвета.
- **Совместимость `--app-*`**: в `styles.scss` оставлен bridge-блок
  `--app-bg`, `--app-text`, `--app-hint`, `--app-card-bg`, `--app-border`,
  `--app-accent`, `--app-chart-*` и др., указывающий на новые semantic-токены.
  Он нужен runtime-коду графиков и внешним потребителям; новый код должен
  использовать `--color-*`/`--type-*`/component-токены напрямую.
- **Material**: `mat.theme()` по-прежнему задаёт типографику и базовые
  Material-токены; поверх него кнопки, карточки и поля привязаны к
  component-токенам, чтобы Telegram-тема и светлая/тёмная тема выглядели
  согласованно.

## 9. Доступность и контраст

Проверено для пар «текст/фон» (WCAG 2.1 AA: ≥ 4.5:1 для обычного текста,
≥ 3:1 для крупного текста и элементов управления):

| Пара | Светлая | Тёмная |
|---|---|---|
| основной текст на поверхности | 17.85:1 | 15.72:1 |
| приглушённый текст на поверхности | 7.58:1 | 8.67:1 |
| accent на поверхности | 6.46:1 | 9.90:1 |
| accent-текст на accent | 6.46:1 | 10.79:1 |
| success на поверхности / на soft-фоне | 7.29 / 5.86 | 9.27 / 7.08 |
| warning на поверхности / на soft-фоне | 7.09 / 5.69 | 10.69 / 8.04 |
| danger на поверхности / на soft-фоне | 6.57 / 5.19 | 10.51 / 7.87 |
| info на поверхности / на soft-фоне | 6.46 / 5.19 | 9.00 / 6.85 |
| рамка контрола (`--color-border-strong`) на фоне | 3.17:1 | 4.50:1 |

Дополнительно:

- фокус видим на всех интерактивных элементах (глобальное правило
  `:focus-visible` + локальные для таблиц/частей AI-чата);
- touch-target ≥ 44px у кнопок, полей, чипов, переключателей, пунктов
  навигации и `link-button`;
- статусы и предупреждения не передают смысл только цветом: есть текст,
  `role="alert"`/`aria-live`, `aria-checked`, `aria-current`;
- таблицы имеют `caption`, `scope`, подсказку о горизонтальной прокрутке и
  focusable-контейнер;
- `prefers-reduced-motion` отключает переходы и анимации;
- контраст проверен для светлой и тёмной темы; Telegram-цвета наследуются от
  клиента Telegram и могут отличаться, поэтому hint смешивается с основным
  текстом для повышения читаемости.

## 10. Исключения и ограничения

1. **Media queries** используют литеральные px-брейкпоинты (CSS-переменные
   недоступны в условиях `@media`); значения перечислены в разделе 5 и
   синхронизированы с ADR 0017/0018.
2. **Chart series keys** в feature-коде (`#2563eb`, `#047857`, …) — это
   входные идентификаторы серий для `LineChart`, которые маппятся на
   `--app-chart-*` → `--color-chart-series-*`; fallback-темы
   `LIGHT_CHART_THEME`/`DARK_CHART_THEME` в `chart-factory.ts` остаются
   числовыми константами для unit-тестов и окружений без CSS.
3. **Генератор** `web/scripts/generate-tokens.cjs` — копия генератора
   ui-ux-pro-max design-system, лежит в репозитории, чтобы не зависеть от
   глобальной установки плагина. Запуск: `npm run tokens:generate`.
4. **Валидатор** ui-ux-pro-max (`validate-tokens.cjs`) будет ругаться на
   media-query px, chart-константы и тестовые hex-литералы — это ожидаемые
   исключения; в SCSS нет hex/rgb и размерных литералов вне media, что можно
   проверить `rg`.

## 11. Чек-лист для нового UI

- [ ] Использованы semantic/component-токены, нет raw hex/rgb и размеров вне
      media-query.
- [ ] Есть состояния: loading, empty, error, hover, focus-visible, disabled,
      active.
- [ ] Touch-target ≥ 44px; текст ≥ 12px; числа — `tabular-nums`.
- [ ] Проверены светлая, тёмная тема и Telegram-переменные; контраст ≥ 4.5:1.
- [ ] Статус дублируется текстом/ARIA, не только цветом.
- [ ] Таблица доступна с клавиатуры, имеет caption/scope и горизонтальный
      скролл на узких экранах.
- [ ] Новые токены добавлены в `web/design-tokens.json`, CSS перегенерирован
      `npm run tokens:generate`, тесты/линтеры/сборка зелёные.

## 12. Analytics Workspace v2 (расширение)

Реализация утверждённой концепции
[analytics-workspace-design.md](design/analytics-workspace-design.md).
Базовые компоненты и контрастные пары раздела 9 сохраняются; ниже — только
дополнения.

### Цвета и поверхности

| Токен | Назначение | Светлая / тёмная |
|---|---|---|
| `--color-surface-elevated` | popover, dropdown, drawer, dialog | `#FFFFFF` / `#1E293B` |
| `--color-overlay` | подложка модальных слоёв | `rgba(8,13,22,.48)` / `rgba(0,0,0,.64)` |
| `--color-chart-compare` | линия/серия сравнения | neutral-500 / neutral-400 |
| `--color-chart-anomaly` | маркер аномалии | `--color-danger` |
| `--color-heatmap-low/mid/high` | последовательная шкала heatmap | blue-50/300/700 ↔ blue-900/500/200 |

Геометрия уточнена: радиус контролов/кнопок/полей — 8px
(`--primitive-radius-sm`), карточек/панелей — 12px (`--primitive-radius-lg`),
overlay-слоёв — 16px (`--primitive-radius-xl`). Значения заданы
component-токенами `--card-radius`, `--input-radius`, `--button-radius`.

### Типографика

Добавлены: `--type-display` (32/700/1.15, onboarding/access denied),
`--type-numeric-lg` (28/700), `--type-numeric` (22/700),
`--type-numeric-sm` (14/500), `--type-tooltip` (12/400/1.45). Числовые токены
используют `font-variant-numeric: tabular-nums`. Шрифты — системный sans и mono
(внешние шрифты запрещены CSP `font-src 'self' data:`).

### Пространство, слои и оболочка

Добавлены: `--layout-sidebar-collapsed` (64px), `--layout-topbar-height` (56px),
`--layout-grid-gap` (16px), `--layout-table-row-height` (40px),
`--layout-table-row-height-compact` (36px), `--layout-drawer-width` (416px),
`--z-dropdown` (20), `--z-drawer` (30), `--z-dialog` (40), `--z-toast` (50),
`--shell-*`, `--toolbar-*`, `--datagrid-*`, `--tabs-*`, `--drawer-*`,
`--popover-*`, `--tooltip-*`, `--dialog-*`, `--toast-*`, `--skeleton-*`,
`--empty-*`, `--saved-view-*`, `--command-*`, расширения `--kpi-*` и `--chart-*`.

### Новые компоненты

- **Data Grid (Проводник данных):** sticky header и закреплённая первая колонка,
  hover/selected строки, resize-ручки, групповые строки, виртуальное окно,
  пагинация; токены `--datagrid-*`.
- **Tabs:** underline и segmented-варианты, высота 44px, индикатор 2px accent;
  токены `--tabs-*`.
- **Drawer / Dialog / Popover / Tooltip:** overlay, focus trap, Esc, возврат
  фокуса; поверхности `--color-surface-elevated`, тени `xs/sm/md`.
- **Command Palette:** глобальный поиск (`Ctrl/⌘K`), `role="dialog"` +
  combobox/listbox, группы результатов; токены `--command-*`.
- **Saved View Card / Toast / Skeleton / Empty:** единые состояния для
  сохранённых представлений, уведомлений и загрузки.

### Реализованные экраны и предпочтения

- **Оболочка:** сворачиваемая навигация 240/64px, topbar 56px, хлебные
  крошки, палитра команд (`Ctrl/⌘K`), уведомления, мобильная нижняя
  навигация и лист «Ещё».
- **Обзор / Аналитика / Проводник данных / Отчёты / Сохранённые
  представления / Настройки** собраны на токенах раздела и существующих
  API; состояния loading/empty/error/disabled используют
  `--skeleton-*`, `--empty-*`, `--alert-*`.
- **Предпочтения:** `PreferencesService` хранит тему, плотность, боковую
  панель и форматы чисел/дат в `localStorage`
  (`mp-analytics.preferences.v1`), выставляет `data-theme`/`data-density`
  и синхронизирует тему Telegram; форматтеры реактивны.
- **Проверка:** unit-тесты, lint/format, production-сборка и визуальный
  аудит на 1440/1280/1024/768/375px в светлой и тёмной темах (см. ADR
  0019).
