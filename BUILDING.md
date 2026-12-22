# Сборка, проверка и публикация

Для обычной установки [скачай Windows-Capsule-Setup.exe](https://github.com/paravoc/windows-capsule/releases/latest/download/Windows-Capsule-Setup.exe). Дальнейшие инструкции предназначены для разработки и тестирования.

## Где что работает

| Среда | Что проверяется |
| --- | --- |
| Windows 11 x64 | Сборка приложения и запуск проверок WPF в сеансе с рабочим столом |
| Windows 11 ARM64 | Нативная сборка `win-arm64` и та же команда проверок на машине ARM64 |
| Windows Server 2022 и 2025 | Сборка и проверки WPF на стандартных исполнителях GitHub Actions |
| Ubuntu и macOS | Работа с заметками, JSON, закреплениями и напоминаниями без графического интерфейса |
| Linux-контейнер Docker | Переносимые проверки и сборка EXE под Windows x64 или ARM64 |

[WPF работает только в Windows](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/). Целевая версия API проекта — Windows 10, сборка 19041. Само значение в файле проекта не подтверждает совместимость с конкретной редакцией Windows 10. Для такой проверки запусти сценарий в виртуальной машине с нужной версией Windows и рабочим столом.

## Windows

Установи [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) по [global.json](global.json). Нужен доступ к NuGet для первой сборки. Из корня репозитория запусти в PowerShell

```powershell
.\scripts\Test-Windows.ps1
```

Для отдельной проверки распознавания пинга в Windows запусти `dotnet run --project tests/WindowsPingChecks -c Release`. Тест рисует числа от 1 до 159 в памяти и проверяет результат локального распознавания. Ему нужен установленный компонент OCR. Он не снимает экран. На другой сборке Windows или с другим набором языков результат может отличаться.

Сценарий выбирает архитектуру системы, восстанавливает зависимости по `packages.lock.json`, собирает приложение и сверяет заголовок EXE и три файла лицензий. Затем запускает `--verify`, `--verify-drag` и `--verify-notes`. Каждый прогон пишет свои отчёты и кадры в `artifacts/checks`. При ошибке сценарий завершается с ошибкой. Для запуска готовой сборки без SDK нужен [Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) под архитектуру EXE.

Сборка сразу для двух архитектур с одной машины

```powershell
dotnet restore DynamicIsland.csproj --locked-mode
dotnet publish DynamicIsland.csproj -c Release --no-restore -r win-x64 --self-contained false -o artifacts/windows/win-x64
dotnet publish DynamicIsland.csproj -c Release --no-restore -r win-arm64 --self-contained false -o artifacts/windows/win-arm64
```

Для локальной проверки без SDK скопируй папку сборки с лицензиями на тестовый компьютер. Положи [Test.cmd](Test.cmd) рядом с EXE и запусти двойным щелчком. Понадобится только .NET Desktop Runtime 10. Этот вариант запускает три набора проверок прямо через EXE и работает без PowerShell. Отчёты и кадры сохраняются в `artifacts\checks`. Для запуска из командной строки без ожидания нажатия клавиши используй `Test.cmd --no-pause`.

На каждом тестовом компьютере проверь масштаб интерфейса 100%, 125% и 150%, перенос к краю экрана, переподключение монитора и сохранение заметок после перезапуска. Для микрофона и камеры используй тестовый звонок и проверь, что индикатор исчез после отключения. Для FPS нужны совместимые источник кадров и графический драйвер. Проверка с имитацией событий не подтверждает работу конкретного драйвера.

## Переносимые проверки

```sh
dotnet run --project tests/PortableChecks/PortableChecks.csproj -c Release
```

Проект компилирует общие исходники приложения. Он проверяет перенос старых заметок, поиск, порядок закреплений, сохранение, архив, обрезку текста и однократное срабатывание напоминаний на тестовых данных. Эти же проверки входят в `--verify-notes`.

## Docker

Запускай из корня проекта в режиме Linux-контейнеров с BuildKit. Для первой сборки нужны доступ к Microsoft Container Registry и NuGet. Отдельная команда запускает только переносимые проверки.

```sh
docker build --target checks --progress=plain .
```

Экспорт файлов для Windows

```sh
docker build --build-arg RID=win-x64 --output type=local,dest=artifacts/docker/win-x64 .
docker build --build-arg RID=win-arm64 --output type=local,dest=artifacts/docker/win-arm64 .
```

Финальный этап выдаёт папку с EXE и лицензиями через [локальный экспорт Docker](https://docs.docker.com/build/exporters/local-tar/). Для каждого варианта используй свой каталог. Запускай EXE на Windows. [Параметр EnableWindowsTargeting](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/netsdk1100) позволяет собрать его на Linux. На Windows x64 можно проверить экспорт без повторной сборки

```powershell
.\scripts\Test-Windows.ps1 -Runtime win-x64 -AppDirectory .\artifacts\docker\win-x64
```

## GitHub Actions

[Сценарий проверок](.github/workflows/checks.yml) запускается при push, pull request и вручную через **Actions → Desktop checks → Run workflow**. Он использует [стандартные среды GitHub](https://docs.github.com/en/actions/reference/runners/github-hosted-runners). Для приватных репозиториев учитывай доступные минуты. У workflow есть доступ к содержимому только для чтения. EXE, снимки экрана и отчёты не загружаются в артефакты и релизы.

## Установщик

Сценарий **Actions → Windows installer → Run workflow** запускается вручную из ветки `main`. На отдельной машине он проверяет контрольную сумму и подпись Inno Setup, собирает автономные версии x64 и ARM64, упаковывает их в один установщик и проверяет установку и удаление на Windows x64. Установщик выбирает нужную архитектуру сам. Локальные данные пользователя остаются в профиле.

Перед созданием черновика [Test-InstallerStartup.ps1](scripts/Test-InstallerStartup.ps1) проверяет готовый EXE в чистых профилях Windows x64 и ARM64. Сценарий проверяет ярлык, автозапуск при первой установке, сохранение выбора при переустановке, переход с переносной копии и удаление. Он запускается только на машинах GitHub Actions.

После успешной проверки отдельное задание получает право на запись для создания черновика выпуска. Перед публикацией проверь контрольную сумму и сам файл. Установщик не подписан. Для новой версии измени номер в `DynamicIsland.csproj`.

После публикации сохрани SHA-256 проверенного установщика в [installer/release.sha256](installer/release.sha256). При обновлении этого файла в `main` [Test public installer](.github/workflows/check-download.yml) скачивает последнюю версию по ссылке из README без авторизации. На Windows x64 и ARM64 он сверяет файл с проверенной суммой, проверяет установку в стандартную папку, ярлык в меню «Пуск», работу приложения и удаление. Повторить проверку можно через **Actions → Test public installer → Run workflow**.

Для локальной сборки без установки приложения нужен подписанный компилятор [Inno Setup](https://jrsoftware.org/isinfo.php) 7.1.1 и PowerShell 7. Подставь путь к ISCC.exe в команду

```powershell
./scripts/Build-Installer.ps1 -Compiler 'C:\Tools\Inno Setup 7\ISCC.exe'
```

Флаг `-Verify` устанавливает и удаляет программу для текущего пользователя. Запускай эту проверку только на чистой тестовой машине.

## Публикация

Для доставки обновления установленным копиям 1.8.5 и новее запусти `./scripts/Sign-Update.ps1 -Setup <путь к проверенному EXE>` на машине и в учётной записи Windows, где создан ключ выпуска. Скрипт проверяет контрольную сумму из `installer/release.sha256`. Опубликуй готовый EXE в выпуске с соответствующим тегом `v<версия>`. Затем помести полученный `installer/update.json` в основную ветку. Описание обновления подписывается отдельно от EXE. При утрате закрытого ключа потребуется ручная установка версии с новым открытым ключом.

- **Исходники.** Это модификация [kadrxy/Dynamic-Island](https://github.com/kadrxy/Dynamic-Island/tree/ef415ab1019b1a543a08a3df0781c61cdf22aa73). Сохрани [текст MIT и имя автора](LICENSE), [лицензию PresentMon](PresentMon-LICENSE.txt) и [уведомления о зависимостях](THIRD-PARTY-NOTICES.txt). В новый репозиторий можно перенести содержимое распакованного архива исходников вместе со скрытой папкой `.github`. Личные настройки из AppData туда не входят.
- **Название.** Для собственного продукта выбери отдельное название и проверь подписи в интерфейсе, значок, имена пакетов и скриншоты. [Dynamic Island — товарный знак Apple](https://www.apple.com/legal/intellectual-property/trademark/appletmlist.html). См. [правила Apple для названий продуктов](https://www.apple.com/legal/intellectual-property/guidelinesfor3rdparties.html).
- **Готовая программа.** Перед распространением EXE проверь [условия Windows SDK](https://aka.ms/WinSDKLicenseURL), в том числе раздел 2(a), и [список разрешённых к распространению компонентов](https://learn.microsoft.com/en-us/legal/windows-sdk/redist#microsoftwindowssdknetref). В состав EXE входят Microsoft.Windows.SDK.NET.dll и WinRT.Runtime.dll. Условия SDK включают требования к уведомлению об авторских правах и условиям, которые принимают получатели. Сохрани файлы лицензий рядом с EXE. Библиотека PresentMon из установленного драйвера Intel в архив не входит.

Архив исходников текущего коммита без истории Git, сборок и локальных файлов

```sh
git archive --format=zip --prefix=windows-capsule/ -o ../windows-capsule-source.zip HEAD
```
