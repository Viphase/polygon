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

## Материалы для разработки

Миграция `ProjectGallery` добавляет обложки, ссылки, новости, подписки и жетоны. Для существующей базы достаточно применить миграции. Ранее созданные работы остаются доступны с текстовыми карточками.

При первом запуске на пустой базе в Development создаются 12 демонстрационных проектов. Их обложки лежат в `Polygon/Data/Demo` и копируются в каталог сборки для локального запуска. Фотографии взяты с [Unsplash](https://unsplash.com/license). Исходные изображения — [cosmos](https://images.unsplash.com/photo-1446776811953-b23d57bd21aa), [botany](https://images.unsplash.com/photo-1416879595882-3373a0480b5b), [robot](https://images.unsplash.com/photo-1485827404703-89b55fcc595e), [ceramics](https://images.unsplash.com/photo-1493106641515-6b5631de4bb9), [sound](https://images.unsplash.com/photo-1511379938547-c1f69419868d), [zine](https://images.unsplash.com/photo-1543002588-bfa74002ed7e), [trail](https://images.unsplash.com/photo-1470770841072-f978cf4d019e), [planner](https://images.unsplash.com/photo-1497366754035-f200968a6e72), [sport](https://images.unsplash.com/photo-1546519638-68e109498ffc), [screen](https://images.unsplash.com/photo-1485846234645-a62644f84728), [arch](https://images.unsplash.com/photo-1487958449943-2429e8be8625), [waves](https://images.unsplash.com/photo-1500375592092-40eb2168fd21). Лицензия шрифта Manrope находится в [каталоге шрифтов](../Polygon/wwwroot/fonts/Manrope-LICENSE.txt).
