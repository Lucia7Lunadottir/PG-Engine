# Android и Quest: как это устроено у Unity и что нужно нам

Разведка 18.12.2026, только чтение: файлы Unity 6000.6.7f1 на её диске, пакеты Stride 4.4.3 в `~/.nuget/packages`,
код движка. Ничего не установлено и не собрано. Что не проверено запуском — помечено.

## Как Unity собирает .apk (по его файлам)

Папка `/mnt/Main/Unity/Hub/Editor/6000.6.7f1/Editor/Data/PlaybackEngines/AndroidPlayer`.

| Часть | Где у Unity | Что делает |
|---|---|---|
| Готовый движок под телефон | `Variations/il2cpp/Release/Libs/arm64-v8a/libunity.so`, `libmain.so` | движок Unity уже собран в машинный код под arm64; при сборке игры его не компилируют, а кладут как есть |
| Код игры | IL2CPP (`Variations/il2cpp`) или Mono (`Variations/mono`) | IL2CPP: C# → C++ → NDK собирает `libil2cpp.so` (машинный код). Mono: сборки `.dll` + среда Mono, код компилируется на телефоне (JIT) |
| Вход Android | `Source/GameActivity`, `Apk/UnityManifest.xml`, `LauncherManifest.xml` | Java-активити (GameActivity из Android Game Development Kit) запускает `libmain.so`, тот — движок |
| Сборка пакета | `Tools/GradleTemplates/*.gradle`, `Tools/gradle`, `bundletool-all-1.17.2.jar` | Unity пишет проект Gradle из шаблонов (`launcher` + `unityLibrary`), Gradle собирает `.apk`, bundletool — `.aab` для Google Play |
| Инструменты | `SDK` (platforms 32–37, build-tools 36), `NDK` r27 (27.2), `OpenJDK` 17.0.18 | SDK — сборка пакета и подпись; NDK — компилятор C/C++ под arm64; Java — для Gradle |

Главная мысль: у Unity под телефон **заранее собран весь движок** (`libunity.so`). При сборке игры компилируется только
код игры (IL2CPP) и всё складывается в пакет через Gradle.

## Что есть у нас

| Часть | Что есть | Вывод |
|---|---|---|
| Stride под Android | у `Stride.Engine/Graphics/Games/Core/Native` 4.4.3 есть сборки `net10.0-android36.0` и natives `android-arm64` | Stride умеет Android сам |
| Графика Stride на Android | в `Stride.Graphics.dll` для Android 120 вызовов `vk*`, ни одного `gl*` | **Vulkan**, как у нас на Linux — шейдеры SPIR-V те же (кэш — отдельный, не проверено) |
| Вход Android у Stride | `StrideActivity` в `Stride.Games` для Android | как GameActivity у Unity: Java-активити, которая запускает игру |
| Окно у нас сейчас | `PlayerRun.cs`: `GameContextSDL` (окно SDL) | на телефоне нужен контекст Android от `StrideActivity`, не SDL |
| Наши библиотеки на C | `engine/native`: `pgphysics` (Box3D), `pgmesh` (meshoptimizer), `pgaudio` (miniaudio), CMake | собираются NDK из Unity под `arm64-v8a` тем же CMake (не пробовали) |
| SDL3 (`ppy.SDL3-CS`) | natives под Android есть | для управления; окно — от Stride |
| Сборка .NET под Android | нужна часть .NET «android» (`dotnet workload install android`, Microsoft, MIT) — **у нас нет**; ставится в `/usr/share/dotnet` (root), значит через sudo | без неё проект `net10.0-android` не соберётся |
| Машинный код (как IL2CPP) | .NET Android по умолчанию — Mono с JIT, как вариант Mono у Unity; NativeAOT для Android в .NET 10 — не проверяли | 10.12 NativeAOT на Linux: движок собирается, падает на первом сообщении (JSON без описания типов), ~230 предупреждений |
| Файлы игры | `GameFiles` читает папку `Data` рядом с игрой | на телефоне папки нет: файлы внутри пакета (ассеты Android) — `GameFiles` должен уметь читать оттуда |
| Quest | Quest = Android + OpenXR | OpenXR у Stride 4.4.3 только для DirectX 11 (`BUILD.md`); на Quest — свой OpenXR поверх Vulkan (`Silk.NET.OpenXR` уже в пакетах) |

## Отличие от Unity, которое важно

У Unity движок под телефон собран заранее, а мы собираем свой движок из исходников сами. Значит, проект Android у нас
состоит из: наш движок (C#) + Stride (готовые пакеты под Android) + наши C-библиотеки (собрать NDK) + Java-вход
(`StrideActivity`) + файлы игры внутри пакета. Gradle, как у Unity, не нужен: .NET Android сам собирает и подписывает `.apk`.

## Шаги, если решим делать

1. Поставить `dotnet workload android` (единственная загрузка; SDK, NDK, Java — из Unity, только чтение).
2. Собрать `pgphysics`, `pgmesh`, `pgaudio` под `arm64-v8a` NDK из Unity.
3. Отдельный проект `PG.Android` (`net10.0-android`): `StrideActivity`, игра без редактора, без SDL-окна.
4. `GameFiles`: чтение из ассетов пакета.
5. Пустая сцена на устройстве → её сцена → управление касанием → качество для телефона.
6. NativeAOT (машинный код, как IL2CPP) — после того как работает на Mono.
7. Quest: OpenXR на Vulkan.

## Открытые вопросы

- Есть ли устройство (телефон, Quest) для проверки по USB (`adb` установлен).
- Кэш шейдеров Vulkan с Linux подойдёт телефону или нужна своя сборка — проверить на устройстве.
- NativeAOT для Android в .NET 10 — узнать по документации Microsoft до начала шага 6.
