# Архитектура PeerSync

Проект: PeerSync · Версия: v1.0 (MVP) · Авторы: Качкин Максим (Tech Lead, слои и классы), Снегирев Даниил (PO/SM, раздел 8) · Дата: 15.12.2026
Основание: ТЗ `docs/gost/34.602-89_TZ.md` (tz-v1.1). Диаграммы: `/uml` (Class, Sequence, Use Case, Activity), схема БД.

## 1. Общая схема

Настольное приложение Windows 10/11 на C# 14 / .NET 10 (LTS): WPF + MVVM, Entity Framework Core 10 (Code First), MS SQL Server 2022 Express. Клиент-серверной части нет: приложение напрямую работает с локальной БД.

## 2. Слои решения `PeerSync.sln`

| Проект | Слой | Содержимое | Зависит от |
|---|---|---|---|
| `PeerSync.UI` | Представление | Views (WPF), ViewModels (`AuthViewModel`, `FeedViewModel`, `RequestsViewModel`, `ChatViewModel`, профиль), настройка DI и Serilog | `PeerSync.Core` |
| `PeerSync.Core` | Логика | `IMatchingService` / `MatchingService`, `AuthService`, `ChatService`, `VersionCheckClient`, фоновый опрос (`PeriodicTimer`) | `PeerSync.Data` |
| `PeerSync.Data` | Данные | `PeerSyncDbContext`, сущности, конфигурации, миграции EF Core | — |

Правило зависимостей: `UI → Core → Data`, обратных ссылок нет. ViewModel не обращается к `DbContext` напрямую, только к интерфейсам из `Core`. Объекты связываются через `Microsoft.Extensions.DependencyInjection`.

## 3. Основные классы и связи

| Класс / интерфейс | Назначение |
|---|---|
| `AuthViewModel` | Вход и регистрация (`LoginCommand`, `RegisterCommand`) → `AuthService` |
| `FeedViewModel` | Лента и отправка запроса (`LoadFeedCommand`, `SendRequestCommand`) → `IMatchingService`, `ChatService` |
| `RequestsViewModel` | Входящие и исходящие запросы (`AcceptCommand`, `SendRequestCommand`) → `ChatService` |
| `ChatViewModel` | Сообщения и опрос (`SendMessageCommand`, `StartPollingAsync`) → `ChatService` |
| `IMatchingService` | `CalcPercent(a, b)`, `GetFeedAsync(userId, page)`; реализация `MatchingService` |
| `AuthService` | `RegisterAsync`, `VerifyPbkdf2` (PBKDF2-HMAC-SHA256, соль 16 байт, ≥ 600 000 итераций) |
| `ChatService` | `SendRequestAsync`, `RespondAsync`, `PollMessageAsync` (опрос каждые 3 с) |
| `VersionCheckClient` | `HttpClient`: GET `version.json` на GitHub при запуске, таймаут 5 с, 1 повтор |
| `PeerSyncDbContext` | Доступ к 9 таблицам, SQL в журнал через `LogTo` |

## 4. Основные потоки

1. **Запуск.** Настраиваются DI и Serilog, читается строка подключения из `appsettings.local.json`. В фоне, не блокируя окно, `VersionCheckClient` запрашивает `version.json`; при ошибке сети приложение работает дальше, ошибка пишется в журнал.
2. **Лента (F-03, F-04).** `FeedViewModel` → `IMatchingService.GetFeedAsync` → загрузка данных из БД, перевод слотов в UTC (`TimeZoneInfo`), расчёт процента, сортировка, страница из 20 карточек. Подробно: `matching.md`.
3. **Запрос и чат (F-06–F-08).** `SendRequestAsync` создаёт запись в `MatchRequests` (статус «Ожидает»); `RespondAsync` ставит «Принят» и открывает чат; `PollMessageAsync` каждые 3 с выбирает новые сообщения из `Messages`.

Проверка версии и алгоритм F-03 развязаны: расчёт процента не обращается к сети.

## 5. Данные

9 таблиц в 3НФ: `Users`, `Profiles`, `Subjects`, `UserSubjects`, `Goals`, `UserGoals`, `Availability`, `MatchRequests`, `Messages`. Схема ведётся миграциями EF Core (скрипты `db/01_schema.sql`, `db/seed.sql` задают ту же схему и справочники). Множественные внешние ключи к `Users` настроены с `DeleteBehavior.Restrict`.

## 6. Системные компоненты

- Журналирование: Serilog, каталог `%LOCALAPPDATA%\PeerSync\logs\`, суточная ротация, хранение 7 суток (очистка через `System.IO`).
- Фоновая задача: `Task` + `PeriodicTimer` (опрос сообщений, в v1.2 также уведомлений).

## 7. Безопасность

Пароли хранятся только в виде хеша и не попадают в журналы. Доступ к чатам и запросам проверяется на принадлежность пользователю. Строка подключения лежит в `appsettings.local.json` (в `.gitignore`). SQL выполняется только через EF Core (параметризация).

## 8. Задел на развитие

Ядро построено вокруг интерфейсов и слоя `Core`, поэтому новые функции добавляются расширением, а не переписыванием.

| Версия | Функция | Что добавляется | Что остаётся без изменений |
|---|---|---|---|
| v1.1 | **F-05 Фильтры ленты** | Необязательный параметр `FeedFilter` (предмет, цель, день, мин. %) в `IMatchingService.GetFeedAsync(userId, page, filter = null)`; условия применяются в LINQ до расчёта процента | Формула F-03, схема БД; вызовы без фильтра работают как раньше |
| v1.1 | **F-09 Удаление напарника** | Метод удаления пары в `ChatService`; новый статус `MatchRequests.Status` («Удалён»), чат становится «только чтение» (миграция меняет CHECK) | Таблицы и история `Messages` |
| v1.2 | **F-10 Уведомления** | Интерфейс `INotificationService`, таблица `Notifications` (миграция); события создают `SendRequestAsync`, `RespondAsync`, отправка сообщения; опрос добавляется в уже существующий цикл `PeriodicTimer` | Остальные сервисы и экраны |
| v2.0 | **ML-матчинг** | Новая реализация `IMatchingService` (например `MlMatchingService`), подключаемая заменой регистрации в DI; те же входные данные, при недоступности модели откат на `MatchingService` | `FeedViewModel`, UI, схема БД |
| v2.0 | **Роли и модерация (JWT)** | Интерфейс `IAuthService` вместо прямого `AuthService`; колонка `Role` в `Users` и таблица жалоб (миграции); выдача и проверка JWT; экраны модерации по роли | Профили, лента, чат |

Как это работает на практике:

- UI зависит только от интерфейсов, поэтому замена реализации (ML, новая авторизация) делается в одном месте: регистрации DI.
- Схема БД меняется только добавлением (новые таблицы, колонки, статусы) через миграции EF Core, поэтому данные MVP сохраняются.
- Новые требования получают ID, user story и тест в `traceability.md`, а перенос функций фиксируется в `docs/roadmap.md`.
