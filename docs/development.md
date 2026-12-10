# Разработка и перенос проекта

## Запуск из текущей структуры

В корне репозитория лежит каталог `Polygon/` с решением. Само веб-приложение находится ещё на уровень ниже. Для запуска текущей `main` нужны .NET SDK 10, PostgreSQL и CLI `dotnet-ef` версии 10.x. Первый запуск в Development обращается к таблицам, поэтому сначала примените миграции к своей локальной БД.

```sh
cd Polygon/Polygon
dotnet restore
dotnet user-secrets set 'ConnectionStrings:PolygonMain' 'Host=localhost;Database=polygon_main;Username=YOUR_USER;Password=YOUR_PASSWORD'
dotnet ef database update --context AppDbContext
dotnet run --launch-profile https
```

Подставьте данные своей локальной роли PostgreSQL, у которой есть права на базу. Если инструмент EF ещё не установлен, выполните `dotnet tool install --global dotnet-ef --version '10.*'`. Для локального HTTPS при необходимости доверьте сертификат командой `dotnet dev-certs https --trust`. Откройте [список проектов](https://localhost:7014/projects). На текущей `main` по адресу `/` открывается шаблонная страница. В Development `DbSeeder` добавляет примеры, только когда все четыре таблицы профилей, проектов, участников и задач пусты.

В проверенной версии `feature/auth` появляется отдельная строка `PolygonAuth`. После её слияния сверьте итоговый `Program.cs`, добавьте настройку в том же каталоге и до запуска примените миграции обоих контекстов. Оба подключения задаются локально.

```sh
dotnet user-secrets set 'ConnectionStrings:PolygonAuth' 'Host=localhost;Database=polygon_auth;Username=YOUR_USER;Password=YOUR_PASSWORD'
dotnet ef database update --context AppDbContext
dotnet ef database update --context AuthDbContext
```

## Перенос после слияния авторизации

Предлагаемая раскладка поднимает решение и веб-проект ровно на один уровень. Решение остаётся соседом каталога приложения, поэтому относительный путь внутри `.slnx` уже правильный. Пространства имён, маршруты, идентификатор User Secrets и файлы миграций сохраняются.

```text
Сейчас                                 Цель
Polygon/Polygon.slnx                    Polygon.slnx
Polygon/Polygon/Polygon.csproj          Polygon/Polygon.csproj
Polygon/Polygon/Components/             Polygon/Components/
Polygon/Polygon/Data/                   Polygon/Data/
Polygon/Polygon/Services/               Polygon/Services/
README.md, docs/                        README.md, docs/
```

1. Дождаться слияния рабочей ветки авторизации в `main`. Проверить состав влитого PR, включая миграции и новые страницы. Сверить и запустить именно результат слияния. Сделать перенос отдельным PR поверх него, без параллельных изменений схемы.
2. В чистой рабочей копии посмотреть `git ls-tree HEAD Polygon/`. В проверенных ветках внутри только решение и каталог приложения. Если к моменту слияния появятся другие файлы, заранее определить их целевое место. Убедиться, что имя `polygon-layout-tmp` свободно. Команды выполняются из корня репозитория.

   ```sh
   git mv Polygon polygon-layout-tmp
   git mv polygon-layout-tmp/Polygon Polygon
   git mv polygon-layout-tmp/Polygon.slnx Polygon.slnx
   ```

3. Перенести оставшиеся после шага 2 файлы по назначению и проверить, что `git ls-files polygon-layout-tmp/` пуст. Обновить команды запуска в документации на `cd Polygon`, проверить пути сборки и публикации, которые могли появиться вместе с авторизацией. Поиск `git grep -n -e 'Polygon/Polygon' -e 'Polygon.slnx'` поможет найти ссылки. Ссылка `Polygon/Polygon.csproj` внутри решения должна по-прежнему разрешаться относительно него.
4. Сравнить `git diff --cached --find-renames --summary` и полный diff с ожидаемыми перемещениями. Проверить `dotnet sln Polygon.slnx list`, `dotnet build Polygon.slnx`, затем из `Polygon/` выполнить `dotnet ef migrations list --context AppDbContext` и `dotnet ef migrations list --context AuthDbContext` с локальными подключениями. Обе истории миграций должны совпадать с версиями до переноса.
5. Запустить сайт с прежними локальными БД, открыть существующий проект по сохранённой ссылке, проверить стили, вход и выход. Передать напарнику новые команды. Если проверка на той же БД проходит до переноса и падает после, исправить путь в PR переноса. Отдельный коммит переноса можно откатить без изменения базы.
