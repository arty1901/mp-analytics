# Мультипользовательские рабочие пространства — схемы

- **Статус:** визуализация целевой архитектуры (код ещё не менялся)
- **Дата:** 2026-12-29
- **Связанное ТЗ:** [multi-user-workspaces.md](../tasks/multi-user-workspaces.md)
- **Формат:** Mermaid. Схемы отображаются в GitHub, GitLab, VS Code, JetBrains и
  других просмотрщиках с поддержкой Mermaid; при необходимости код можно открыть
  на mermaid.live.

Схемы показывают, как устроена система после внедрения рабочих пространств:
кто и как получает доступ, где проходят границы владения данными, как защищаются
ключи WB/Ozon, что делают фоновые задачи и как проходит миграция.

---

## 1. Компоненты и доверенные зоны

```mermaid
flowchart TB
    subgraph CLIENT [Клиентская зона — не доверенная]
        MINI["Telegram Mini App<br/>Angular 22"]
        TGB["Telegram-чат / бот"]
    end

    subgraph API [Периметр API — доверенный]
        AUTH["Аутентификация<br/>initData → AllowedUser → JWT"]
        WCTX["WorkspaceContext<br/>X-Workspace-Id → membership → role"]
        ROLE["Проверка роли<br/>Owner / Admin / Editor / Viewer"]
        WSAPI["Workspace Management API<br/>/api/v1/workspaces/{id}"]
        DOMAIN["Доменные сервисы<br/>WorkspaceScope обязателен"]
        SECRET["SecretEnvelopeService<br/>DEK + KEK + AAD"]
    end

    subgraph BG [Фон и бот]
        JOBS["Sync / Alerts / Reports / AI / Digests<br/>WorkspaceDeletionJob"]
        BOT["Telegram Bot handler<br/>поиск активного членства"]
    end

    subgraph DATA [Хранилища и ключи]
        DB[("PostgreSQL<br/>workspace_id / account_id<br/>account_credentials")]
        S3[("S3<br/>workspaces/{workspaceId}/reports/...")]
        KEK[("Кольцо KEK<br/>env / docker secret<br/>KMS-ready")]
    end

    subgraph EXT [Внешние системы]
        WB["WB API"]
        OZ["Ozon API"]
        LLM["LLM provider"]
        TGAPI["Telegram Bot API"]
    end

    MINI -->|"POST /auth/telegram"| AUTH
    MINI -->|"доменные запросы:<br/>Bearer JWT + X-Workspace-Id"| WCTX
    MINI -->|"управление workspace"| WSAPI
    AUTH -->|"проверка is_active"| DB
    WCTX -->|"членство и роль"| DB
    WCTX --> ROLE
    ROLE --> DOMAIN
    WSAPI -->|"membership по id в пути"| DB
    WSAPI --> DOMAIN
    DOMAIN --> DB
    DOMAIN --> S3
    DOMAIN --> SECRET
    SECRET --> DB
    SECRET --> KEK
    SECRET -->|"ключ расшифрован<br/>только в памяти"| WB
    SECRET -->|"ключ расшифрован<br/>только в памяти"| OZ
    DOMAIN -->|"только агрегаты workspace"| LLM
    DOMAIN --> TGAPI
    TGB <--> TGAPI
    JOBS --> DOMAIN
    BOT -->|"workspaceId из членства"| DOMAIN
    JOBS --> S3
    JOBS --> DB

    classDef untrusted fill:#fff7ed,stroke:#c2410c,color:#7c2d12;
    classDef secret fill:#fef2f2,stroke:#dc2626,color:#7f1d1d;
    classDef storage fill:#ecfdf5,stroke:#059669,color:#064e3b;
    class MINI,TGB untrusted;
    class SECRET,KEK secret;
    class DB,S3 storage;
```

Клиент не является доверенной зоной: он присылает JWT и идентификатор workspace,
но не роль. Роль, членство и принадлежность данных определяются только на сервере.
Расшифрованные ключи WB/Ozon существуют только в памяти процесса на время вызова
внешнего API.

---

## 2. Первый вход, личное пространство и выбор workspace

```mermaid
sequenceDiagram
    autonumber
    actor U as Пользователь
    participant M as Mini App
    participant A as API
    participant W as WorkspaceService
    participant DB as PostgreSQL

    U->>M: Открывает Mini App в Telegram
    M->>A: POST /api/v1/auth/telegram (initData)
    A->>DB: Найти AllowedUser по Telegram ID
    alt Нет допуска или пользователь неактивен
        A-->>M: 401/403
    else Допуск есть
        A-->>M: JWT (sub = AllowedUser.Id)
        M->>A: GET /api/v1/me (Bearer JWT)
        A->>DB: Выбрать членства в workspace с deleted_at IS NULL
        alt Членств нет
            A->>W: ensurePersonalWorkspace(userId)
            W->>DB: Транзакция: workspace + membership(Owner)
            Note over W,DB: Повторный/параллельный вход<br/>не создаёт дубль
        end
        A-->>M: Профиль + список memberships (workspaceId, name, role)
        M->>M: Выбрать сохранённый workspace<br/>или первый доступный
        M->>A: Доменный запрос + Bearer JWT + X-Workspace-Id
    end
```

Если пользователя заранее пригласили в чужой workspace, личное пространство не
создаётся. Выбор workspace в браузере — только удобство навигации; право доступа
всегда проверяется сервером заново.

---

## 3. Авторизация доменного запроса

```mermaid
sequenceDiagram
    autonumber
    participant C as Клиент
    participant A as API
    participant DB as PostgreSQL
    participant S as Доменный сервис + WorkspaceScope

    C->>A: GET/POST /api/v1/...<br/>Authorization: Bearer JWT<br/>X-Workspace-Id: uuid
    A->>DB: Проверить JWT sub и AllowedUser.IsActive
    alt JWT невалиден или пользователь неактивен
        A-->>C: 401
    else Пользователь активен
        alt Заголовок X-Workspace-Id отсутствует или некорректен
            A-->>C: 400 workspace_required
        else Заголовок передан
            A->>DB: membership(workspaceId, userId)<br/>workspace.deleted_at IS NULL
            alt Членства нет или workspace удаляется
                A-->>C: 404 (не раскрываем существование)
            else Членство есть
                A->>A: Проверить роль/возможность эндпоинта
                alt Роль недостаточна
                    A-->>C: 403
                else Роль достаточна
                    A->>S: WorkspaceScope(workspaceId, accountIds)
                    S->>DB: Запрос только в пределах scope
                    DB-->>S: Строки workspace
                    S-->>A: DTO без секретов
                    A-->>C: 200
                end
            end
        end
    end
    Note over A,DB: Management-маршруты /workspaces/{id}<br/>авторизуются по id в пути и не требуют<br/>X-Workspace-Id
```

Один и тот же запрос с чужим `workspaceId` или чужим `accountId`/`reportId` не
отличается для клиента от несуществующего: сервер отвечает `404`, не подтверждая
существование чужого объекта.

---

## 4. Роли и права

```mermaid
flowchart LR
    V["Viewer<br/>• просмотр дашбордов, аналитики, таблиц<br/>• просмотр и скачивание отчётов workspace"]
    E["Editor<br/>всё из Viewer +<br/>• запуск синхронизации<br/>• себестоимость и каталог<br/>• правила алертов<br/>• создание отчётов и запросы к ИИ"]
    AD["Admin<br/>всё из Editor +<br/>• ключи и подключения WB/Ozon<br/>• участники Editor/Viewer<br/>• журнал аудита<br/>• переименование workspace"]
    OW["Owner<br/>всё из Admin +<br/>• назначение Owner/Admin<br/>• передача владения<br/>• удаление workspace"]

    V -->|"расширяет"| E
    E -->|"расширяет"| AD
    AD -->|"расширяет"| OW

    CHECK["Проверка на каждом запросе:<br/>workspace_members из БД<br/>+ политика эндпоинта"]
    CHECK -.->|"источник истины"| V
    CHECK -.->|"источник истины"| E
    CHECK -.->|"источник истины"| AD
    CHECK -.->|"источник истины"| OW

    classDef role fill:#eff6ff,stroke:#2563eb,color:#1e3a8a;
    classDef check fill:#f8fafc,stroke:#64748b,color:#0f172a;
    class V,E,AD,OW role;
    class CHECK check;
```

В workspace всегда остаётся хотя бы один Owner. Admin не может менять Owner/Admin;
отзыв членства действует со следующего запроса, даже если JWT ещё не истёк.

---

## 5. Модель данных и границы владения

### 5.1. Ядро арендатора

```mermaid
erDiagram
    ALLOWED_USER {
        uuid id PK
        string username
        bigint telegram_user_id
        bool is_active
    }
    WORKSPACE {
        uuid id PK
        string name
        uuid created_by
        timestamptz deleted_at
    }
    WORKSPACE_MEMBER {
        uuid workspace_id PK
        uuid user_id PK
        string role
        timestamptz created_at
    }
    ACCOUNT {
        uuid id PK
        uuid workspace_id
        string marketplace
        string name
        bool is_active
    }
    ACCOUNT_CREDENTIAL {
        uuid account_id PK
        string key_id
        text wrapped_dek
        text ciphertext
        smallint cipher_version
        timestamptz updated_at
    }

    ALLOWED_USER ||--o{ WORKSPACE_MEMBER : "состоит"
    WORKSPACE ||--o{ WORKSPACE_MEMBER : "имеет участников"
    WORKSPACE ||--o{ ACCOUNT : "владеет кабинетами"
    ACCOUNT ||--o| ACCOUNT_CREDENTIAL : "имеет конверт секрета"
    ALLOWED_USER |o--o{ WORKSPACE : "создал"
```

`allowed_users` остаётся платформенным допуском и не принадлежит workspace.
Уникальность кабинета — `(workspace_id, marketplace, name)`. Удаление workspace
каскадно удаляет участников, кабинеты, секреты и доменные данные, но **не** записи
аудита.

### 5.2. Карта владения доменными данными

```mermaid
flowchart TB
    WS["WORKSPACE<br/>граница аренды и доступа"]
    ACC["accounts<br/>workspace_id NOT NULL<br/>уникальность по workspace"]
    CRED["account_credentials<br/>1:1 к кабинету<br/>только Owner/Admin"]
    AU["allowed_users<br/>платформенный допуск<br/>не принадлежит workspace"]

    subgraph ACCTSCOPE [Данные кабинета — account_id]
        ADATA["products, price_snapshots, stock_snapshots<br/>orders, order_items, sales<br/>sync_runs, raw_payloads, ad_stats<br/>analytics / finance / funnel / review /<br/>search / supply / competitor сущности"]
    end

    subgraph WSSCOPE [Данные workspace — workspace_id NOT NULL]
        WDATA["cost_histories, cost_imports<br/>product_links, product_link_histories<br/>alert_rules, alert_events<br/>report_jobs<br/>ai_messages, ai_usage"]
    end

    AUD["audit_log_entries<br/>workspace_id — неизменяемый снимок без FK<br/>auth.* / admin.* → workspace_id NULL"]

    AU -.->|"допуск к сервису"| WS
    WS --> ACC
    ACC --> CRED
    ACC --> ADATA
    WS --> WDATA
    WS -.->|"снимок для аудита"| AUD

    classDef owner fill:#eff6ff,stroke:#2563eb,color:#1e3a8a;
    classDef scoped fill:#ecfdf5,stroke:#059669,color:#064e3b;
    classDef audit fill:#fefce8,stroke:#ca8a04,color:#713f12;
    class WS,ACC owner;
    class ADATA,WDATA,CRED scoped;
    class AUD audit;
```

Любой доступ к данным выполняется через `WorkspaceScope`: для таблиц с
`account_id` принадлежность определяется через `accounts.workspace_id`, для таблиц
из `WSSCOPE` — напрямую по `workspace_id`.

---

## 6. Конвертное шифрование ключей WB/Ozon

### 6.1. Запись ключа

```mermaid
sequenceDiagram
    autonumber
    actor A as Owner/Admin
    participant API as API + WorkspaceContext
    participant S as SecretEnvelopeService
    participant K as IKeyEncryptionKeyProvider
    participant DB as PostgreSQL
    participant M as WB/Ozon API

    A->>API: PUT /settings/...<br/>Bearer JWT + X-Workspace-Id + ключ
    API->>API: Проверить членство и роль Owner/Admin
    API->>M: Валидировать ключ<br/>(plaintext только в памяти)
    M-->>API: OK или ошибка
    Note over API: При ошибке валидации<br/>старый секрет не меняется
    API->>S: Protect(plaintext, scope:<br/>workspaceId, accountId, marketplace)
    S->>S: DEK = random(32 байта)<br/>AES-256-GCM(ключ, AAD = scope)
    S->>K: Wrap(DEK, scope, active key_id)
    K-->>S: key_id, wrapped_dek
    S->>DB: UPSERT account_credentials<br/>(ciphertext, wrapped_dek, key_id, version)
    DB-->>API: OK
    API-->>A: Только статус hasCredentials / updatedAt
    Note over S,DB: Plaintext, DEK и KEK не пишутся<br/>в БД в открытом виде, логи, аудит или ответы
```

### 6.2. Чтение ключа и вызов маркетплейса

```mermaid
sequenceDiagram
    autonumber
    participant W as Sync / Alert / Report service
    participant DB as PostgreSQL
    participant S as SecretEnvelopeService
    participant K as IKeyEncryptionKeyProvider
    participant M as WB/Ozon API

    W->>DB: SELECT account_credentials<br/>WHERE account_id IN WorkspaceScope
    DB-->>W: ciphertext, wrapped_dek, key_id, version
    W->>S: Unprotect(envelope, scope)
    S->>K: Unwrap(wrapped_dek, key_id, scope)
    K-->>S: DEK (в памяти)
    S->>S: AES-256-GCM decrypt(ciphertext, AAD = scope)
    alt AAD, тег или key_id не совпали
        S-->>W: Ошибка расшифровки (fail closed)
    else Успех
        S-->>W: Plaintext ключа (в памяти)
        W->>M: Запрос с расшифрованным ключом
        M-->>W: Данные кабинета
        W->>S: Очистить буферы после использования
    end
```

AAD включает `workspaceId`, `accountId` и `marketplace`. Поэтому ciphertext одного
кабинета нельзя переставить в другой кабинет или workspace: расшифровка завершится
ошибкой.

### 6.3. Ротация KEK и перевыпуск DEK

```mermaid
flowchart LR
    OLD["account_credentials<br/>key_id = old<br/>wrapped_dek, ciphertext"]
    UNWRAP["Развернуть DEK<br/>KEK_old + AAD scope"]
    WRAP["Завернуть DEK<br/>KEK_new + AAD scope"]
    NEW["UPDATE:<br/>key_id = new<br/>wrapped_dek = new<br/>ciphertext без изменений"]
    COMPROMISE["Компрометация DEK/ключей:<br/>новый DEK + новый nonce/ciphertext<br/>+ перевыпуск ключей у WB/Ozon"]

    OLD --> UNWRAP --> WRAP --> NEW
    COMPROMISE -.->|"отдельная операция"| OLD

    classDef keyop fill:#fef2f2,stroke:#dc2626,color:#7f1d1d;
    class UNWRAP,WRAP,COMPROMISE keyop;
```

Плановая ротация KEK переупаковывает только DEK и не расшифровывает учётные
данные. При компрометации перевыпускаются DEK, ciphertext и, при необходимости,
сами ключи у маркетплейса.

---

## 7. Фон, бот, ИИ, отчёты и уведомления

```mermaid
flowchart LR
    subgraph TRIGGERS [Триггеры]
        SCH["Планировщик"]
        REQ["Запрос пользователя"]
        WH["Telegram webhook"]
    end

    subgraph JOBS [Обработчики — всегда со scope]
        SYNC["Sync<br/>перебор accounts<br/>scope = workspace + account"]
        ALERT["AlertCheck<br/>правила workspace"]
        REPORT["ReportWorker<br/>report.workspace_id"]
        AI["AI / Weekly Insights<br/>workspace + user + день"]
        DEL["WorkspaceDeletionJob<br/>workspace.deleted_at"]
        CLN["Cleanup<br/>только по сроку хранения"]
        BOT["Bot handler<br/>активное членство"]
    end

    subgraph EFFECT [Результаты]
        DATA["Запись/чтение только WorkspaceScope"]
        S3["S3 workspaces/{id}/reports/..."]
        NOTIFY["Telegram:<br/>только участники workspace<br/>ChatId проверен"]
        CACHE["Кэш: ключ включает workspaceId"]
    end

    SCH --> SYNC
    SCH --> ALERT
    SCH --> REPORT
    SCH --> AI
    SCH --> DEL
    SCH --> CLN
    REQ --> SYNC
    REQ --> REPORT
    REQ --> AI
    WH --> BOT
    BOT --> DATA
    BOT --> NOTIFY
    SYNC --> DATA
    ALERT --> DATA
    ALERT --> NOTIFY
    REPORT --> DATA
    REPORT --> S3
    REPORT --> NOTIFY
    AI --> DATA
    AI --> CACHE
    DEL --> S3
    DEL --> DATA
    CLN --> DATA
    CLN --> S3

    classDef scope fill:#eff6ff,stroke:#2563eb,color:#1e3a8a;
    classDef effect fill:#ecfdf5,stroke:#059669,color:#064e3b;
    class SYNC,ALERT,REPORT,AI,DEL,BOT scope;
    class DATA,S3,NOTIFY,CACHE effect;
```

Нет фонового пути, который читает бизнес-данные без `workspaceId`. Алерты и
уведомления уходят только участникам workspace; явный `ChatId` проверяется на
принадлежность активному участнику. Кэш ИИ и метрик без workspace в ключе запрещён.

### 7.1. Скачивание и доставка отчёта

```mermaid
flowchart LR
    GET["GET /reports/{id}/download"] --> CHK{"Членство + роль +<br/>report.workspace_id = scope?"}
    CHK -->|"нет"| DENY["404 / 403"]
    CHK -->|"да"| URL["Presigned URL<br/>TTL 1–5 минут"]

    DONE["ReportWorker завершил отчёт"] --> SIZE{"Файл ≤ 50 МБ?"}
    SIZE -->|"да"| DOC["Telegram: документ"]
    SIZE -->|"нет"| LINK["Telegram: короткая ссылка 5 минут<br/>+ подсказка /report id"]
    LINK --> CMD["Пользователь: /report id"] --> BOTCHK{"Активное членство?"}
    BOTCHK -->|"нет"| DENY
    BOTCHK -->|"да"| URL

    classDef deny fill:#fef2f2,stroke:#dc2626,color:#7f1d1d;
    classDef ok fill:#ecfdf5,stroke:#059669,color:#064e3b;
    class DENY deny;
    class URL,DOC ok;
```

Presigned URL остаётся bearer-ссылкой внутри своего TTL; поэтому TTL короткий,
а повторная выдача возможна только после проверки членства.

---

## 8. Миграция существующих данных

```mermaid
flowchart TD
    START(["Старт миграции"]) --> PRE["Preflight:<br/>backup БД + проверка KEK<br/>воркеры остановлены"]
    PRE --> SCHEMA["EF-миграция:<br/>workspaces, workspace_members,<br/>account_credentials, nullable workspace_id"]
    SCHEMA --> HAS{"Есть legacy-данные?"}
    HAS -->|"нет"| FRESH["Чистая установка:<br/>первый вход → личный workspace"]
    HAS -->|"да"| OWNER{"OwnerUsername задан?"}
    OWNER -->|"нет"| FAIL["Fail-closed:<br/>миграция остановлена"]
    OWNER -->|"да"| LEGACY["Создать legacy workspace «Основное»<br/>назначить Owner и явных members"]

    LEGACY --> BACKFILL["Backfill данных в legacy workspace<br/>account-scoped наследуют через account_id<br/>auth.*/admin.* аудит остаётся NULL"]
    BACKFILL --> ALERTS["Проверить alert_rules.chat_id"]
    ALERTS --> ALERTOK{"Все chat_id привязаны<br/>к участникам workspace?"}
    ALERTOK -->|"да"| SECRETS["v1 ciphertext → v2:<br/>per-account DEK + AAD<br/>проверить расшифровку"]
    ALERTOK -->|"нет"| FLAG{"Явный флаг<br/>ClearUnboundAlertChatIds?"}
    FLAG -->|"нет"| FAIL
    FLAG -->|"да"| CLEAR["Очистить chat_id + аудит<br/>получатели по умолчанию"]
    CLEAR --> SECRETS

    SECRETS --> S3MIG["S3-отчёты:<br/>copy → verify → update object_key<br/>→ delete old key"]
    S3MIG --> STRICT["NOT NULL + новые уникальные индексы<br/>удалить legacy-колонку секретов"]
    STRICT --> CUTOVER["Переключить backend + frontend<br/>JWT совместимы, нужен X-Workspace-Id"]
    CUTOVER --> DONE(["Проверка counts, прав и секретов"])

    classDef fail fill:#fef2f2,stroke:#dc2626,color:#7f1d1d;
    classDef ok fill:#ecfdf5,stroke:#059669,color:#064e3b;
    class FAIL fail;
    class DONE ok;
```

До завершения шага секретов старые ключи доступны через legacy-путь только для
миграции. После записи новых данных откат возможен только восстановлением backup.

---

## 9. Удаление workspace

```mermaid
stateDiagram-v2
    state "Активен" as Active
    state "Удаляется (deleted_at)" as Deleting
    state "Удалён (строки workspace нет)" as Deleted

    [*] --> Active: workspace создан
    Active --> Deleting: Owner подтвердил DELETE
    note right of Deleting
        deleted_at установлен сразу
        членство и доменные запросы → 404
        API отвечает 202 Accepted
    end note
    Deleting --> Deleting: ошибка S3 / БД → повтор
    Deleting --> Deleted: S3-объекты удалены,<br/>данные удалены каскадом
    Deleted --> [*]: аудит сохранён
```

С момента `deleted_at` workspace недоступен для всех, включая Owner. Фоновая
`WorkspaceDeletionJob` удаляет объекты под префиксом
`workspaces/{workspaceId}/...`, затем строку workspace с каскадом данных и секретов.
Записи аудита не имеют FK-каскада и остаются для разбора инцидентов и комплаенса.

---

## 10. Что важно увидеть на схемах

1. **Граница аренды — workspace.** Все доменные данные либо имеют `workspace_id`,
   либо принадлежат кабинету с `workspace_id`.
2. **Роль не приходит с клиента.** JWT подтверждает только пользователя; членство и
   роль читаются из БД на каждом запросе.
3. **Секреты не покидают сервер.** В БД лежат ciphertext и wrapped DEK; ключ
   расшифровывается только в памяти для вызова WB/Ozon.
4. **Фон и бот не глобальные.** Каждая задача получает workspace/account scope,
   проверяет получателей и не смешивает кэши.
5. **Миграция и удаление fail-closed.** Нет угаданного владельца, молчаливой выдачи
   прав или молчаливой потери алертов; аудит переживает удаление workspace.
