# Локальная разработка

В корне находится `Polygon.slnx`, в каталоге `Polygon/` — приложение и его `Polygon.csproj`. Для запуска нужны .NET SDK 10, PostgreSQL и `dotnet-ef` 10.x. Если инструмент EF ещё не установлен, выполните `dotnet tool install --global dotnet-ef --version '10.*'`.

## Первый запуск

Создайте две локальные базы PostgreSQL и выдайте своей роли права на создание таблиц в обеих. Замените значения `YOUR_USER` и `YOUR_PASSWORD` на локальные данные. Выполните из корня репозитория следующие команды.

```sh
dotnet build Polygon.slnx
cd Polygon
dotnet user-secrets set 'ConnectionStrings:PolygonMain' 'Host=localhost;Database=polygon_main;Username=YOUR_USER;Password=YOUR_PASSWORD'
dotnet user-secrets set 'ConnectionStrings:PolygonAuth' 'Host=localhost;Database=polygon_auth;Username=YOUR_USER;Password=YOUR_PASSWORD'
dotnet ef database update --context AppDbContext
dotnet ef database update --context AuthDbContext
dotnet run --launch-profile https
```

Если сертификат разработки ещё не настроен, выполните `dotnet dev-certs https --trust`. Для входа используйте HTTPS, поскольку cookie авторизации требует защищённого соединения.

## Проверка

Откройте [проекты](https://localhost:7014/projects). В Development при пустых таблицах профилей, проектов, участников и задач приложение добавляет демонстрационные записи. Для проверки создания проекта зарегистрируйте локальный аккаунт, войдите и откройте [форму проекта](https://localhost:7014/projects/create). Убедитесь, что после публикации работу можно найти в каталоге и открыть по постоянной ссылке.

## Миграции

Миграции основной базы лежат в `Data/Migrations/Main`, учётных записей — в `Data/Auth/Migrations`. Для проверки из каталога приложения выполните `dotnet ef migrations list --context AppDbContext` и `dotnet ef migrations list --context AuthDbContext`. При переходе со старой структуры каталогов прежние настройки User Secrets и обе истории миграций сохраняются.
