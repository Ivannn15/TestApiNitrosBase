# TestApiNitrosBase

Учебный Web API на C#, хранит тесты в MS SQL Server

Что умеет:
- создать тест
- обновить тест
- удалить тест
- копировать тест
- получить тест по id
- копировать случайные вопросы из одного теста в другой
- получить список тестов с пагинацией и фильтрами

## Стек

- .NET 8
- ASP.NET Core Web API
- Dapper
- MS SQL Server

## Структура

- `TestApiNitrosBase/Application` - бизнес логика и валидация
- `TestApiNitrosBase/Infrastructure` - доступ к БД и SQL
- `TestApiNitrosBase/Presentation` - контроллеры и middleware
- `TestApiNitrosBase/Sql` - SQL скрипты

## Запуск

1. Поднимаем SQL Server
2. Создаем базу `TestApiNitrosBaseDb`
3. Выполняем скрипты по порядку:
   - `TestApiNitrosBase/Sql/001_create_schema.sql`
   - `TestApiNitrosBase/Sql/002_seed_themes.sql`
   - `TestApiNitrosBase/Sql/004_create_idempotency_table.sql`
4. Настраиваем строку подключения `DefaultConnection`:
   - `TestApiNitrosBase/appsettings.json`
5. Запускаем API:
   - `dotnet run --project TestApiNitrosBase/TestApiNitrosBase.csproj`

Swagger: `http://localhost:5164/swagger`

## Эндпоинты

- `POST /api/tests`
- `PUT /api/tests/{testId}`
- `DELETE /api/tests/{testId}`
- `POST /api/tests/{testId}/copy`
- `GET /api/tests/{testId}`
- `POST /api/tests/copy-random-questions`
- `GET /api/tests?pageNumber=1&pageSize=20&name=abc&themeIds=<guid>&themeIds=<guid>`

## Idempotency

Для `POST` и `PUT` можно передавать заголовок `Idempotency-Key`

Поведение:
- тот же ключ + то же тело = возвращается сохраненный результат
- тот же ключ + другое тело = `409 Conflict`

## тестовые темы

- `11111111-1111-1111-1111-111111111111` - C#
- `22222222-2222-2222-2222-222222222222` - ASP.NET Core
- `33333333-3333-3333-3333-333333333333` - SQL
- `44444444-4444-4444-4444-444444444444` - Алгоритмы
- `55555555-5555-5555-5555-555555555555` - ООП
