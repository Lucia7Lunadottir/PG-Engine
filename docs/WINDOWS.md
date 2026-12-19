# Windows

Её цель (11.12): **сам редактор — и на Windows, как Unity**, а не только собранные игры.

## Папка с PG Engine.exe (19.12)

`python3 package-windows.py [--zip]` на Linux собирает `dist/windows/PG Engine/`: исходники из git (HEAD), движок
под win-x64, Python 3.14 для Windows с PyQt6 и numpy (python.org и PyPI, кэш `~/.cache/windows-bundle`) и
`PG Engine.exe` — запускатель на C (`tools/windows_bundle/launcher.c`, собирает mingw-w64). Вывод Python пишется в
`logs/start.log`; закрылся с ошибкой — окно с путём к журналу. .NET 10 SDK для Windows
(с сайта Microsoft, сверка SHA-512) лежит в `dotnet\` рядом с .exe, запускатель ставит его первым в PATH — ставить на
Windows ничего не нужно. Папка целиком — около 1,3 ГБ.

Проверено под Wine без экрана: движок «Сцены» рисует на видеокарте (Vulkan), окна C# (`--editor`) и геймпады отвечают.

Proton: Qt берёт `icuuc.dll` из Windows (есть с Windows 10 1903), в Proton её нет — PyQt6 не грузился
(«DLL load failed while importing QtWidgets»). Теперь в `python/fallback-dlls` лежит `icuuc.dll` из пакета wine
(LGPL; прослойка к `icu.dll`, которая в Proton есть), `python/sitecustomize.py` подключает её, только если в System32
своей нет. Проверено: префикс без системной — без запасной ошибка, с ней PyQt6 грузится; с системной запасная не подключается.

## Как запустить вручную

1. Поставить Python 3, `pip install PyQt6` и .NET 10.
2. Движок собрать на Linux под Windows: `engine/build-windows.sh` (нужен mingw-w64), готовое лежит в
   `engine/src/PG.EditorHost/bin/Release/net10.0/win-x64`.
3. Скопировать папку PG Engine вместе с этой сборкой на Windows и запустить `start.bat`.

## Что уже сделано для Windows

| Что | Как |
|---|---|
| Запуск редактора | `start.bat`; редактор сам выбирает `win-x64` (`engine/process.py`) и не пытается собирать движок (`app/engine_build.py`) |
| Кадры движок → редактор | общий файл в памяти (`FrameMemory.cs` ↔ `engine/frames.py`, `mmap`). На Windows движок открывает его с `FileShare.ReadWrite` — без этого редактор получал отказ и «Сцена» была пустой (19.12, под Wine) |
| Разговор редактор ↔ движок | stdin/stdout на Windows — `EditorPipes` (FileStream по описателю): трубы QProcess асинхронные, `Console.In` на них падал «операция ввода-вывода ещё идёт» (19.12, её backtrace). Кодировка UTF-8 |
| Пульт `pgctl` | на Windows — именованный канал `\\.\pipe\pg-engine` (тот же, что слушает редактор через `QLocalServer`) |
| Сборка игры | `dotnet publish` запускается напрямую, без `sh` (11.12); родные библиотеки под Windows собирает mingw только на Linux |
| Видео в игре | ролики переводятся в кадры при сборке — ffmpeg игре не нужен (`VIDEO.md`) |
| Пути | везде `pathlib`; настройки — `QSettings`, кэш — `QStandardPaths` |

## 11.12: игра для Windows падала и висла — исправлено

Её игра под Proton: Direct3D 11 и 12 падали до первого кадра, Vulkan вис при смене сцены (на Linux всё стабильно).

| Что | Почему | Как теперь |
|---|---|---|
| Direct3D 11 падал сразу | `Freed.Collect` (возврат видеопамяти под Vulkan) звал то, чего у Direct3D 11 нет | только на Vulkan |
| Direct3D 11 и 12: шейдер отбора деревьев не собирался | Stride просил 10-й уровень Direct3D, шейдеру нужен 11-й | `HostGame.PrepareContext`: 11-й |
| Vulkan вис (и Direct3D тоже бы) | Stride ждёт ядра пустым циклом, а .NET под Wine не может остановить такой цикл для уборки мусора — взаимная блокировка | под Wine Stride в один поток (`Player/Wine.cs`) |
| упала — следующий API не брался | переход был, только если не создалось само устройство | любое падение до первого кадра; прошлый журнал — `Player-prev.log` |

Проверка без окна, на этом же Linux: `engine/wine-check.sh "<папка игры>"` — игра проходит все сцены; Direct3D — через DXVK из Proton.
Её игра «Peace in the Abyss» (обе сцены): Vulkan, Direct3D 11, Direct3D 12 и «Автоматически» — `exit 0`; без DXVK
Direct3D 11 и 12 не заводятся, и игра сама берёт Vulkan. Ещё не сделано: готовые шейдеры Vulkan в сборку для Windows — первый
запуск собирает их сам (на Linux они едут с игрой).

## Не проверено на настоящей Windows

Ничего из этого не запускалось на Windows — только сборка движка и запуск под Wine без окна. Первый запуск
покажет настоящие ошибки. Самые вероятные места:

- **Удаление временной папки кадров** — Windows не даёт удалить файл, пока он открыт в памяти (`mmap`):
  при выходе может остаться папка `pg-engine-…` во временных файлах. Не опасно, но некрасиво.
- **Сборка игры под Windows на самой Windows**: родные библиотеки (`pgphysics.dll`) должны лежать готовыми рядом с
  движком — их собирает `build-native-windows.sh` на Linux.
- **ffmpeg** для видео в «Сцене» и при сборке — на Windows его нет: положить `ffmpeg.exe` рядом с редактором
  (тогда же решить, какую сборку брать: у ffmpeg разные лицензии сборок).
- **Шрифты и тема**: проверены только на Linux (KDE).
- **Графика**: Vulkan есть почти на любой видеокарте; Direct3D 11 — запасной.

## Что ещё сделать (по порядку)

1. Запуск на настоящей Windows (или виртуальной машине с видеокартой) — список ошибок.
2. `check.sh` / `start.sh` / `engine/build.sh` → скрипты на Python, одинаковые везде (сейчас `.sh` только для Linux).
3. Установщик: Python, PyQt6 и .NET — внутрь одной папки (как у Unity Hub), чтобы ничего не ставить руками.
4. ffmpeg рядом с редактором.
