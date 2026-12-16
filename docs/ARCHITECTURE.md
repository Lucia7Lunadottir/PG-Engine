# Архитектура: как не написать спагетти

Правила проверяет `tests/test_architecture.py`. Нельзя ослаблять тест, чтобы код прошёл:
сначала делить код.

## Кто чем владеет (решение 16.12.2026)

У каждого дела **один** хозяин. Копия на второй стороне запрещена: это две системы на одно — спагетти.

| Дело | Хозяин | Где |
|---|---|---|
| движок, игра | C# | `engine/src` |
| окна редактора (что видно и как отвечает мыши) | C# | `engine/src/PG.Editor` |
| форматы и формулы, которые видит игра | C# | `PG.Core`, `PG.Particles`, `PG.LogicGraph` |
| главное окно, доки, меню, запуск процессов | Python (Qt) | `editor/pg_editor/app`, `panels`, `scene` |
| документ и отмена — данные | Python | `editor/pg_editor/core` |
| что можно сделать с данными (команды) | Python | `editor/pg_editor/app/remote_*.py` — их зовут окна (`Bridge.Call`) и `pgctl` |

Куда новое:
- **окно, кнопка, поле** — C# (`EditorWindow`); данные окно **спрашивает** командой, само не считает;
- **формула или формат, которые увидит игра** — C#; редактору нужен результат — спросить движок;
- **правка данных** — команда в `app/remote_*.py`, внутри — `doc.edit` (иначе мимо Ctrl+Z);
- **на пути кадра Python не стоит**: кадр — движок → общая память → окно; правки уходят движку пачкой перед кадром.

## Где ООП, где ECS

- **Редактор (Python): ООП и SOLID.** Окна и инструменты — объекты со своей ролью.
- **Игра (C#): ECS.** Тысячи врагов — данные (struct) и системы, без наследования.
- **Ядро движка (C#): ООП на границах.** Интерфейсы для рендера, звука, файлов; внутри
  горячих циклов — простые массивы struct.

## Исходники

```
editor/            редактор (Python)
  pg_editor/
    core/          данные и правила: без окон, мыши и переводов
      unity/       перенос из Unity: сцены, префабы, материалы, Shader Graph, номера FBX
      anim/        клипы, контроллеры аниматора, кости, Timeline
      assets/      файлы проекта: модели, материалы, шейдеры, графы, данные, паспорта .meta
      land/        земля: высоты, слои, сплайны, лес, соседние куски
      input/       управление: действия, привязки
      (остальное)  документ, схема, разделы, заготовки, «Логика»
    engine/        связь с движком
    widgets/       поля, иконки, общие меню
    scene/         окно сцены, tools/ — инструменты
    panels/        окна и панели: у каждого своя папка
    app/           сборка: главное окно, меню, проект
    data/          компоненты, узлы, размеры форм (JSON)
    commands.py    список команд        kit.py  темы и переводы
  tests/
engine/            движок (C#)
  src/PG.Core/         данные сцены, без графики
  src/PG.Rendering/    рисование через Stride, Views/ — виды компонентов
  src/PG.Game/         то, чем пользуется код игры:
    Core/              World, GameCode, [System], компоненты, сцены, время, отладка
    Math/              Mathf, векторы, цвет, Random, Transform
    Look/              Renderer, Light, частицы, VFX, видео, интерфейс, физика из кода
    Locomotion/ Animations/ Cameras/ Inputs/ Sounds/ Terrains/ Navigation/ Languages/ Canvases/
  native/              Box3D на C и прослойка pg_physics.c
  src/PG.Physics/      физика для игры
  src/PG.Devices/      геймпады через SDL3
  src/PG.Generators/   понимает [System] и пишет связующий код; понятные ошибки PG001–PG006
  src/PG.EditorHost/   программа, которая рисует для редактора и запускает игру
    Link/              разговор с редактором: сообщения, команды, кадры
    Scene/             окно «Сцена»: рисование, свет, физика, гизмо, предпросмотр
    Play/              игра: в окне Game и собранная
    Player/ Canvases/ Timeline/
  tests/
docs/
```

Кто кого не знает: `core` — никого; `widgets` — панели и сцену; `scene` и `panels` — друг
друга; `PG.Core` — Stride. Протокол между половинами: `PROTOCOL.md`.

## Куда добавлять новое

| Что | Куда | Менять ли старый код |
|---|---|---|
| компонент, узел графа | `data/*.json` | нет |
| инструмент сцены | класс `Tool` + строка в `scene/tools/__init__.py` | нет |
| вид компонента в 3D | класс `IComponentView` + строка в `SceneDrawing` | нет |
| то, что в мире одно (туман) | класс `IWorldView` + строка в `SceneDrawing` | нет |
| просьба редактора к движку | `commands.On("имя", …)`: общая — `HostGame.ListenAlways`, файлы — `AssetCommands`, игра — `PlayCommands`, вкладка «Сцена» — `EditorView.Listen`; строка в `PROTOCOL.md` | нет |
| вид света в редакторе | класс `LightGizmo` + строка в `LIGHTS` | нет |
| готовые наборы значений | `[ComponentPreset]` в `engine/src/PG.Game/Components/Presets/` | нет |
| значок или рамка поверх 3D | класс `Drawer` + строка в `OVERLAY` | нет |
| предмет, который виден только в редакторе (рамка, контур) | `RenderGroup = GizmoLayer.Group`: не отражается и не светится | нет |
| поле «Свойств», которое видно не всегда | `[ShowIf]`, `[HideIf]`, `[KeepShown]` у поля struct компонента, не `if` в коде | нет |
| профиль сборки: новая настройка | `PROFILE` в `core/build_settings.py` и строка в `engine/src/PG.Editor/Building/BuildWindow.cs` | — |
| превью ноды | строка в `NODES` (`core/assets/graph_preview.py`) | нет |
| галочка в списке «Гизмо» | строка в `KINDS` (`scene/gizmo_options.py`) и перевод | нет |
| оси инструментов | класс в `scene/tools/spaces.py` + строка в `SPACES` | нет |
| способ привязки | класс `Placer` + строка в `PLACERS` | нет |
| форма | `data/meshes.json`, `[Choice]` у поля Mesh в `PG.Game/Components/MeshRenderer.cs` и `Primitives.cs` | — |
| иконка | `widgets/icons/имя.svg` | нет |
| команда меню | строка в `commands.py` | нет |
| вид поля в свойствах | класс `FieldEditor` + строка в `EDITORS` | нет |
| раздел документа | класс `Section` + строка в `SECTIONS` | нет |

Если для новой вещи нужна цепочка `if вид == ...`, значит, нужен новый класс.

## Пределы

Файл до 300 строк, функция до 40, класс до 25 методов, наследование до 3 уровней своих
классов, без глобальных переменных. Предпочитать состав, а не наследование:
`HandleTool` держит внутри `SelectTool`, а не наследует его.

## Ассеты — ссылками, не текстом

Её правило 14.12.2026 («У нас ассеты есть!»): файл проекта — префаб, Timeline, данные, материал — передаётся
ссылкой-типом, как в Unity `GameObject`, `TimelineAsset`, `ScriptableObject`, а не путём строкой.

| Нужно | Правильно | Нельзя |
|---|---|---|
| сыграть другой Timeline | `self.Director.Play(Intro)`, где `public TimelineLink Intro;` | `Play("Intro.pgtimeline")` |
| поставить префаб | `Enemy.Instantiate(place)`, где `public PrefabLink Enemy;` | `Spawn("Enemy.pgprefab")` |
| узел «Логики» с файлом | параметр `TimelineLink timeline` — на узле выбор файла, вход принимает переменную того же типа | параметр `string` с путём |

Все ссылки — один вид ассетов, `IAssetLink` (`engine/src/PG.Game/Core/Assets`): `PrefabLink`, `TimelineLink`,
`SceneLink`, `AudioClipLink`, `VideoLink`, `MaterialAssetLink`, `TextureLink`, `ModelLink`, `FontLink`, `VfxLink`,
`AnimatorControllerLink`, `UiPageLink`, `DataLink<T>`. Своё `[Asset(...)]` на поле сужает список файлов (небо: hdr, png, jpg). Новый вид файла — одна struct рядом:

```cs
[AssetFiles("pganim")]
public readonly struct AnimationClipLink(string path) : IAssetLink { … }
```

Больше ничего писать не нужно: чтение из сцены (`ScriptFields`), «Свойства» (`Describer`, `BuiltinComponents`),
генератор скриптов, события (вызов метода с таким параметром — выбор файла) и «Логика» (тип переменной, вход узла,
`generated/assets.json`) узнают её по интерфейсу.

Страницы настроек — тоже struct с атрибутами, `[SettingsPage("material")]`, `"model"`, `"project/Game"`
(`engine/src/PG.Game/Settings/`); описание пишет сборка (`--settings`, `data/generated/settings.json`).

Настройки файлов вида (как Import Settings) — struct с полями и атрибутами, `[ImportSettings(typeof(TextureImport))]`
на ссылке: «Свойства» показывают их, когда файл выделен в «Проекте», хранятся они в паспорте `.meta` («import»).

Часть файла (материал внутри модели) — по номеру, а не по имени, как fileID в Unity: слот MeshRenderer.Materials и
настроек модели записан ключом `#2` — материал №2 в `.glb`; имя — только подпись (имена в модели могут повторяться).
Записи до 14.12 по имени движок и редактор понимают, при первой правке они переходят на номера (`mesh_materials.keyed`).
`string` — только где по смыслу нужен текст: надпись, имя, ключ перевода, сообщение.

## Читаемость: одна мысль на строку

Код должна читать и чинить владелица, которая знает C#, а Python — слабо (14.12.2026 она сама разнесла
`ParticleSettings.Read` по полю на строку). Поэтому:

- **Одно присваивание — одна строка.** Не `self.a, self.b, self.c = x, y, z`, а три строки. Инициализатор
  `new X { … }` — по полю на строку, группами через пустую строку.
- **Длинное выражение — через переменные с именами.** Не `f(a(b(c)), d if e else g)` в строку на 200 знаков,
  а `shown = …`, `merged = …`, потом вызов.
- **Длинный `if (…) действие;`** — действие на следующей строке.
- **Лямбда — только короткая.** Делает больше одного вызова — пусть будет методом с именем и описанием.
- **У каждого класса и открытой функции — описание** в `"""…"""` (Python) или `///` (C#): что делает и
  зачем. Из них собираются Scripting API и Editor API на сайте.

Инструменты, которые разносят уже написанное, ничего не меняя по смыслу:
`python3 engine/tools/one_per_line.py engine/src` (C#: инициализаторы и условия) и
`python3 editor/tools/one_per_line.py editor/pg_editor` (Python: кортежные присваивания). Без `--write`
только показывают, сколько строк разнесут.

## Проверка 16.12.2026: где порядок, где нет

Её вопрос: «понять, где спагетти, где нет». Итог — по тестам и по коду.

**Порядок (тесты зелёные):**

- Редактор на Python — `editor/tests/test_architecture.py`: 334 проверки (файл ≤ 300 строк, функция ≤ 40, класс ≤ 25 методов,
  кто кого не знает). 16.12 сама же и сломала два файла («Игра», «Сцена») — разделены: `scene/game_screens.py`,
  `scene/viewport_source.py`.
- Окна редактора на C# — `ArchitectureTests`: файл ≤ 300 строк, каждое окно на `EditorWindow`.
- Весь движок — `ArchitectureTests.NoEngineFileIsADump` (добавлен 16.12): раньше никто не сторожил.
  В `PG.Core`, `PG.LogicGraph`, `PG.Audio`, `PG.Devices`, `PG.Generators` длинных файлов нет совсем.
- Карта движка `docs/map` — `MapTests`: каждый файл описан.

**Долги — длинные файлы** (записаны в тестах, новые не добавлять; разделил — вычеркни):

- окна редактора (10): `EditorStyle.cs` 582, `ExtensionHost.cs` 411, `FileGrid.cs`, `TimelineWindow.cs`, `InputWindow.cs`,
  `BuildWindow.cs`, `KeyStrips.cs`, `InputForms.cs`, `EditorFields.cs`, `HierarchyList.cs`;
- движок (18): `UIElements/Controls.cs` 520, `World.cs` 494, `ModelBatches.cs` 463, `UiDocument.cs` 446, `LiveLight.cs` 424,
  `Emitter.cs` 398, `SceneAnimators.cs`, `AssetLibrary.cs`, `HostGame.cs`, `CameraRig.cs`, `UiPainter.cs`, `Navigator.cs`,
  `UnityParticles.cs`, `Materials.cs`, `PlayGame.cs`, `TerrainView.cs`, `PhysicsWorld.cs`, `PlayUi.cs`.

**Две системы на одно — главный риск.** Редактор на Python, движок на C#: где оба читают один формат или считают одну
формулу, код написан дважды. Совпадение двух половин между собой **не проверяет ни один тест** — каждая проверена только
у себя. Поменял одну — поменяй и вторую, и проверь обе на одних данных.

| Что | Python | C# |
|---|---|---|
| форма дорог и рек на земле | `core/land/land_splines.py` (numpy) | `PG.Core/Terrains/LandSplines.cs` |
| строки высот и краски земли, высота в точке | `core/land/terrain.py` | `PG.Core/TerrainData.cs`, `Terrains/TerrainBrush.cs` |
| строка леса (места деревьев) | `core/land/trees.py` | `PG.Core/Terrains/TreeData.cs` |
| кривые и цвет «за жизнь» | `core/ramps.py` | `PG.Particles/Ramps.cs` |
| превью нод Shader Graph | `core/assets/graph_preview.py` | шейдер `ShaderGraph.cs`, `PgGraphBase.sdsl` (на процессоре — приближённо) |
| мех и контур на превью материала | `core/assets/preview_extras.py` | `Fur/FurShells.cs`, контур в `Materials.cs` (приближённо) |
| поля шейдера кодом (`Properties`) | `core/assets/shader_code.py` | `PG.Core/Graphs/ShaderCode.cs` |
| таблицы переводов (CSV) | `core/texts.py` | `PG.Core/Languages/LocalizationTable.cs` |
| имя компонента из имени графа | `core/logic/names.py` | `PG.LogicGraph/Names.cs` |
| размер кадров видео | `core/video_pack.py` | `VideoStream.Open` |

По решению 16.12 хозяин всех десяти — C#: Python перестаёт считать сам и спрашивает движок. Шаг для каждого:
тест «обе половины совпадают» на её данных → Python-половина удаляется → замер, что не медленнее. Первыми — земля
(сплайны, высоты) и лес. (16.12 копия ядра на C# сделала наоборот — добавила третью копию; откачена.)

**Не спагетти** (граница, а не двойник): «окно на C#, данные и правки на Python» — `app/*_link.py`, `remote_*.py` ↔
`engine/src/PG.Editor/*`. Окно не считает данные само, а спрашивает: одна система, две стороны.
