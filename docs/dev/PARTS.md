# Из чего состоит движок

> Незнакомое слово — в [Словаре](../start/WORDS.md). Впервые меняешь движок — сначала [Новое свойство за руку](../start/FIRST_PROPERTY.md).

Движок — 12 проектов C# в `engine/src` и редактор на Python в `editor/`. Здесь — что в каждом, кто от кого
зависит и где искать, когда что-то меняешь. Общая картина двух программ и кадра — в `ENGINE.md`.

## Проекты C#

| Проект | Что внутри | Зависит от | Тесты |
|---|---|---|---|
| `PG.Core` | чтение сцены и компонентов (`ComponentReader`, `EntityRecord`), импосторы, графы шейдеров (`ShaderCode`), анимация-данные | — | `PG.Core.Tests` |
| `PG.Ui` | свой движок интерфейса: HTML/CSS-страницы (`PG.Pages`), раскладка, рисование, фокус; поверх — UI Toolkit (`PG.UIElements`) | — | `PG.Ui.Tests` |
| `PG.Game` | всё, что видит код игры: `World`, `ObjectLink`, компоненты, время, ввод, корутины, события, сцены, холст (`PG.UI`), камеры | Core, Ui, Friflo ECS | `PG.Game.Tests` |
| `PG.Generators` | генератор кода: из твоих `struct … : IComponent` делает регистрацию, чтение полей и системы | Roslyn | через `PG.Game.Tests` |
| `PG.Physics` | физика (Box3D на C из `engine/native`), касания, лучи | Game | `PG.Physics.Tests` |
| `PG.Navigation` | карта проходимости и агенты (DotRecast) | Game | `PG.Navigation.Tests` |
| `PG.Audio` | звук: источники, микшер, зоны | Game | `PG.Audio.Tests` |
| `PG.Devices` | геймпады и клавиатура (SDL3) | Game | `PG.Devices.Tests` |
| `PG.Particles` | частицы на процессоре | Core | `PG.Particles.Tests` |
| `PG.Rendering` | картинка на Stride: модели, материалы, шейдеры, свет, тени, зеркала, лес, вода, мех, импосторы | Core, Particles, Ui | тесты редактора со снимками |
| `PG.Editor` | расширения редактора на C# и инспектор внутри движка (`Inspector/`) | Ui | `PG.Editor.Tests` |
| `PG.EditorHost` | сама программа движка: слушает редактор, рисует «Сцену» и Game, запускает игру | всё выше | тесты редактора |

Правило зависимостей: стрелки идут только вниз по таблице. `PG.Game` не знает про Stride, поэтому код игры
и его тесты не тянут графику. Если в `PG.Game` понадобилось что-то из `PG.Rendering` — значит, нужен интерфейс
в `PG.Game` и его реализация в `PG.EditorHost` (так сделаны `IPhysics`, `INavigation`, `IAudio`, `IRenderControl`).

## PG.EditorHost по папкам

| Папка | Что |
|---|---|
| `Link/` | разговор с редактором: команды (`AssetCommands`, `BoneCommands`), описание компонентов для «Свойств» (`Describer`) |
| `Scene/` | окно «Сцена»: `SceneDrawing` (кто рисует какой компонент), `EditorView` (сетка, рамки, ручки), `SceneTime`, `ClipMotion` |
| `Play/` | запущенная игра: `PlayGame` (порядок кадра — метод `Prepare`), сцены, UI, звук, ввод, камеры, Timeline |
| корень | `HostGame` (таблица команд `commands.On`), отправка кадров |

## Редактор по папкам

| Папка | Что | Можно ли окна |
|---|---|---|
| `core/` | данные и правила: документ, схема, файлы, «Логика»; подпапки `unity/`, `anim/`, `assets/`, `land/`, `input/` | нет |
| `engine/` | связь с движком: процесс, синхронизация сцены (`scene_sync.py`), строки консоли | нет |
| `widgets/` | поля «Свойств» (`fields.py`, `list_field.py`), общие меню и значки | да |
| `scene/` | окно «Сцена» и инструменты (`tools/`) | да |
| `panels/` | каждое окно в своей папке: `inspector/`, `project/`, `graph/`, `logic/`… | да |
| `app/` | сборка всего: главное окно, меню, проект, связки «панель ↔ файл» | да |
| `data/` | компоненты, узлы графов, настройки — JSON | — |
| `locales/` | переводы, ключи по смыслу (`logic.build`) | — |

`tests/test_architecture.py` следит за правилами: `core/` без PyQt-окон, файлы не длиннее 300 строк,
функции короче 40. Тест не ослабляют — код делят.

## Где что меняют чаще всего

| Хочу | Где |
|---|---|
| новый компонент игры | `struct` в `PG.Game` (или в своём скрипте) — генератор сделает остальное; описание полей — атрибуты на struct с `[AddComponentMenu]` (или `PG.Game/Components/<Имя>.cs`, если движок читает компонент по именам) |
| как компонент выглядит | класс `IComponentView` в `PG.Rendering/Views` + строка в `PG.EditorHost/Scene/SceneDrawing.cs` |
| новый узел «Логики» | метод с `[LogicNode]` в `engine/src/PG.Game/Logic/Nodes/` (страница «Логика»: «Свой узел для всех проектов») |
| новое поле в «Свойствах» | вид поля — `editor/pg_editor/widgets/fields.py` (`EDITORS`), чтение в движке — `ComponentReader` |
| новая команда редактор → движок | `commands.On("имя", …)` в `PG.EditorHost`, отправка — `send(type="имя", …)` в `editor/pg_editor/engine` |
| новый шейдер | `PG.Rendering/Shaders/*.sdsl.txt` (страница «Картинка») |
