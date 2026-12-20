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

Проверьте переходы без обновления страницы.

- Гостем нажмите жетон в результатах поиска. После входа должны восстановиться запрос и фильтры. Жетон выдаётся только по нажатию после входа.
- Подпишитесь на проект, откройте «Проекты», затем «Подписки» и «Мои проекты». После отписки снова перейдите из «Проектов» в «Подписки». Проверьте состав списков.
- Включите два этапа и «Нужна помощь». В выдаче должны остаться проекты любого из выбранных этапов с открытым запросом. Кнопка «Все» очищает выбор тегов, сохраняя текст поиска.

Для публикации требуется от 10 слов в описании. Ссылки не засчитываются, слова через дефис считаются за одно. Сервер проверяет название, описание, запрос помощи, новости и отзывы до записи в базу. Фильтр рассчитан на распространённые выражения и варианты их написания. Для проверки правил и привязки ошибок к полям запустите `dotnet run --file tests/ProjectTextChecks.cs` из корня репозитория.

## Миграции

Миграции основной базы лежат в `Data/Migrations/Main`, учётных записей — в `Data/Auth/Migrations`. Для проверки из каталога приложения выполните `dotnet ef migrations list --context AppDbContext` и `dotnet ef migrations list --context AuthDbContext`. При переходе со старой структуры каталогов прежние настройки User Secrets и обе истории миграций сохраняются.

## Материалы для разработки

Миграция `ProjectGallery` добавляет обложки, ссылки, новости, подписки и жетоны. Для существующей базы достаточно применить миграции. Ранее созданные работы остаются доступны с текстовыми карточками.

При первом запуске Debug-сборки на пустой базе в Development создаются 12 демонстрационных проектов. Их обложки лежат в `Polygon/Data/Demo` и копируются в каталог сборки для локального запуска. Фотографии взяты с [Unsplash](https://unsplash.com/license). Исходные изображения — [cosmos](https://images.unsplash.com/photo-1446776811953-b23d57bd21aa), [botany](https://images.unsplash.com/photo-1416879595882-3373a0480b5b), [robot](https://images.unsplash.com/photo-1485827404703-89b55fcc595e), [ceramics](https://images.unsplash.com/photo-1493106641515-6b5631de4bb9), [sound](https://images.unsplash.com/photo-1511379938547-c1f69419868d), [zine](https://images.unsplash.com/photo-1543002588-bfa74002ed7e), [trail](https://images.unsplash.com/photo-1470770841072-f978cf4d019e), [planner](https://images.unsplash.com/photo-1497366754035-f200968a6e72), [sport](https://images.unsplash.com/photo-1546519638-68e109498ffc), [screen](https://images.unsplash.com/photo-1485846234645-a62644f84728), [arch](https://images.unsplash.com/photo-1487958449943-2429e8be8625), [waves](https://images.unsplash.com/photo-1500375592092-40eb2168fd21). Лицензия шрифта Manrope находится в [каталоге шрифтов](../Polygon/wwwroot/fonts/Manrope-LICENSE.txt).

## Авторизация

Для локальной регистрации нужны логин (3–30 символов) и пароль (8–128 символов). Логин начинается с латинской буквы и может содержать латинские буквы, цифры, точку, дефис и подчёркивание. Регистрация по почте отключена. Ранее созданные аккаунты сохраняют своё имя для входа. У обычных пользователей роль `Student`. Доступ к `/statistics` и пункту меню есть только у `Administrator`. Роли хранятся в базе Identity, назначение через интерфейс не предусмотрено. Пароль обрабатывает ASP.NET Core Identity, в базе хранится его хеш.

### Вход через Google

Создайте OAuth-клиент типа Web application в [Google Cloud](https://console.cloud.google.com/auth/clients). Укажите разрешённый адрес возврата для каждого окружения. Для профиля `https` из репозитория это `https://localhost:7014/signin-google`. Если порт отличается, замените его. Для опубликованного сайта укажите его HTTPS-домен с тем же путём.

Из каталога `Polygon/` задайте два значения через локальное хранилище .NET и перезапустите приложение.

```sh
dotnet user-secrets set "Authentication:Google:ClientId" "YOUR_CLIENT_ID"
dotnet user-secrets set "Authentication:Google:ClientSecret" "YOUR_CLIENT_SECRET"
```

При развёртывании задайте эти параметры через секреты хостинга. Имена переменных окружения — `Authentication__Google__ClientId` и `Authentication__Google__ClientSecret`. Кнопка «Продолжить с Google» появляется на страницах регистрации и входа только при наличии обоих параметров.

Первый успешный вход создаёт обычного пользователя и профиль. Следующие входы используют привязку Identity к идентификатору Google. Совпадение почты с локальным аккаунтом не объединяет профили. Для проверки откройте защищённую страницу, войдите через Google, проверьте возврат на исходную страницу и повторно войдите тем же аккаунтом. [Настройка Google в ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/google-logins?view=aspnetcore-10.0)

## Публикация через Render и Neon

Создайте отдельный проект Neon Free во Франкфурте. В Render выберите New → Blueprint, подключите репозиторий и ветку `main`. Проверьте план Free и отсутствие платных дополнений. Для `NEON_DATABASE_URL` укажите прямой PostgreSQL URL из Neon Connect с отключённым Connection pooling. Строка содержит пароль и хранится только в настройках сервиса. Для исключения доплат используйте бесплатное рабочее пространство без способа оплаты.

При наличии этой переменной оба контекста используют одну базу с проверкой TLS. При запуске приложение применяет миграции до создания ролей. История Identity хранится в `__AuthMigrationsHistory`. Перед изменениями схемы делайте резервную копию. Данные локальной разработки на сервер не переносятся.

Render собирает Dockerfile при обновлении `main`. После публикации проверьте `/health`, каталог, регистрацию и вход. Проверка состояния не обращается к базе. На бесплатном тарифе файловая система временная, поэтому после перезапуска может потребоваться повторный вход. Проекты, обложки и учётные записи хранятся в PostgreSQL. Вход через Google требует отдельной настройки OAuth.

## Администрирование

[Назначение роли, проверка доступа и восстановление данных](administration.md)
