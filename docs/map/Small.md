# Мелкие части движка

Физика, навигация, звук, геймпады, частицы, генератор. У каждой одна задача; код игры зовёт их через `PG.Game`
(`Physics`, `Nav`, `Audio`, `Particles`), а сами они о `PG.Game` почти не знают.

---

## PG.Generators — пишет за тебя связующий код

`engine/src/PG.Generators`. Работает при сборке скриптов: находит `struct … : IComponent` и системы и пишет код, который
их подключает. Его ошибки — понятные сообщения PG001…PG006 в «Консоли».

| Файл | Что в нём |
|---|---|
| `GameCodeGenerator.cs` | **вход**: что нашлось в коде игры и что за неё написать |
| `ComponentModel.cs` (143) | компонент: как прочитать его поля из сцены |
| `UpdateModel.cs` | компонент с `Update` внутри, как MonoBehaviour: дописывает вторую половину |
| `SystemModel.cs` (177) | система `[System]` и класс, который её зовёт |
| `InputModel.cs` | кнопки управления как события, как PlayerInput |
| `Found.cs` | что нашлось в одном месте кода; сравнивается по содержанию |
| `Problems.cs` | понятные ошибки для того, кто пишет игру |

---

## PG.Physics — физика (Box3D)

`engine/src/PG.Physics` + `engine/native/pg_physics.c` (прослойка на C) и `engine/native/box3d`.

| Файл | Что в нём |
|---|---|
| `PhysicsWorld.cs` (307) | **физика**: системы двигают Transform и Velocity, физика замечает и отвечает; ровные шаги |
| `PhysicsWorldExtra.cs` | тела из многих кусков: земля, лес |
| `Body.cs` | из чего сделать тело: неподвижное, двигаемое кодом или живое (`Static`, `Kinematic`, `Dynamic`), форма, масса |
| `BodyReader.cs` (135) | тело из Collider объекта и коробка модели |
| `BodyLines.cs` | контур тела линиями — зелёные контуры в окне «Сцена» |
| `Solids.cs` | треугольники модели для Collider с Shape = Mesh |
| `Ragdolls.cs` | тряпичная кукла: капсула на кость, шаровые суставы; части не задевают друг друга |
| `Wheels.cs` | колёса `WheelCollider`: луч вниз, пружина, сцепление вдоль и вбок; модели внутри колёс |
| `ConvexParts.cs` | подвижное тело по модели: деление на выпуклые части (детали, потом вогнутое пополам) |
| `Joints.cs` (158) | соединения: жёсткое, шарнир, ползун, пружина, верёвка |
| `ContactList.cs` | где ударились: точка, нормаль, сила |
| `Native.cs` | вызовы `pg_physics.c`; порядок полей обязан совпадать |
| `GameLock.cs` | ключ собранной игры — в библиотеке на C, а не в C# |
| `Assembly.cs` | одна строка: отключает проверку маршалинга для вызовов в C |

---

## PG.Navigation — пути (Recast и Detour)

`engine/src/PG.Navigation`.

| Файл | Что в нём |
|---|---|
| `Navigator.cs` (323) | **водит всех NavAgent**: карта в фоне, пути на нескольких ядрах |
| `NavMap.cs` (163) | карта проходимых мест; кто ходит (радиус, рост, склон) |
| `NavGeometry.cs` | из чего мир: треугольники пола и стен |
| `NavFile.cs` | запечённая карта (кнопка «Запечь» у NavMesh) |
| `Flat/Navigator2D.cs` | **водит всех NavAgent2D**: следует за Follow, пересчитывает путь, «жмёт кнопки» героя 2D (бег, прыжок), расходится с другими. → сюда, когда «враг 2D странно ходит» |
| `Flat/FlatGrid.cs` | сетка 2D: твёрдые клетки и сколько метров от каждой до стены |
| `Flat/Navigator2D.SideView.cs`, `Flat/Navigator2D.TopDown.cs` | как агент идёт в виде сбоку (шаги, прыжки, падения) и сверху (точки, расхождение) |
| `Flat/FlatShape.cs` | твёрдое на плоскости: коробка, круг, капсула |
| `Flat/TopDownPlanner.cs` | путь для вида сверху: A* по клеткам, где хватает места, потом выпрямление |
| `Flat/SideViewGraph.cs` | путь для вида сбоку: где можно стоять, шаги, падения с края; `SideViewGraph.Jumps.cs` — прыжки по дуге |
| `Flat/FlatStep.cs` | шаг пути вида сбоку и кто ходит (`Jumper`: тело и прыжок) |

---

## PG.Audio — звук (miniaudio)

`engine/src/PG.Audio` + `engine/native/pg_audio.c` и `engine/native/miniaudio`.

| Файл | Что в нём |
|---|---|
| `AudioPlayer.cs` (299) | **звук игры**: кто слушает, голоса, 3D, микшер |
| `AudioPlayerTimed.cs` | звуки Timeline в игре |
| `Voice.cs` (154) | один голос: громкость, место, затухание |
| `Mixer.cs` (159) | группы микшера: громкость и эффекты на всех сразу |
| `AudioWalls.cs` | насколько звук загорожен стенами |
| `AudioZones.cs` | зоны музыки и эха |
| `TimedVoices.cs` | голоса Timeline: пауза и перемотка работают сами |
| `PreviewSounds.cs` | звук окна Timeline в редакторе |
| `ListenOnce.cs` | послушать один файл в редакторе |
| `SoundMeta.cs` | паспорт звука: метки петли |
| `AudioDevice.cs` | колонки: открываются при первом звуке |
| `Native.cs` | вызовы `pg_audio.c` |
| `Assembly.cs` | одна строка: отключает проверку маршалинга для вызовов в C |

---

## PG.Devices — геймпады (SDL3)

| Файл | Что в нём |
|---|---|
| `Gamepads.cs` (150) | подключённые геймпады, их кнопки и вибрация |
| `PadExtras.cs` | то, чего нет в раскладке Xbox: задние кнопки Steam Deck, «Домой», тачпад |
| `Joysticks.cs` | джойстики, рули, педали — кнопки по номерам |

---

## PG.Particles — частицы (расчёт)

Рисует их `PG.Rendering/Views/Particles`; здесь — как частицы рождаются и летят.

| Файл | Что в нём |
|---|---|
| `Emitter.cs` (398) | **источник частиц**: рождение, полёт, удары, свет частиц |
| `ParticleSettings.cs` (245) | все настройки ParticleSystem: форма, скорость, цвет по жизни, поверхность модели |
| `Ramps.cs` | кривые и градиенты от 0 до 1 |

---

## PG.Import — перенос чужого в проект (Unity)

`engine/src/PG.Import`. Перенос сцен и префабов Unity — целиком здесь (до 16.12 был на Python в `editor/pg_editor/core/unity`). Редактор зовёт
`dotnet PG.EditorHost.dll --unity <файл> <проект> <папка> <editor/pg_editor/data/generated>` и получает строку JSON
`{"target", "lost", "error"}` (`editor/pg_editor/app/unity.py`). На Python остался только контроллер анимации из Unity — он
переедет вместе с ядром анимации.
Порядок и что уже перенесено — `docs/EDITOR_CSHARP.md`, раздел «Ядро по частям». Тесты — `engine/tests/PG.Import.Tests`.

| Файл | Что в нём |
|---|---|
| `Unity/UnityImport.cs` | **вход: перенести файл Unity в проект** (префаб частиц, префаб-модель или сцена); его зовёт редактор командой движка `--unity` |
| `Unity/UnityYaml.cs` | **разбор текстовых файлов Unity** (префаб, сцена, материал): записи по номерам, словари, списки, ссылки |
| `Unity/UnityFiles.cs` | файлы проекта Unity по их номерам (guid): Assets, Packages, Library/PackageCache; путь в нашем проекте |
| `Unity/FileIds.cs` | номера частей модели FBX, как их считает Unity (XXH64) |
| `Unity/UnityMaterials.cs` | **материал Unity (.mat) → наш .pgmat**: картинка, цвет, свечение, вырезка, стороны |
| `Unity/ShaderGraph.cs` | что материалу нужно знать о Shader Graph: вырезка и порог, обе стороны, прозрачность, объявленные свойства |
| `Unity/Bringer.cs` | копирует нужные файлы Unity в наш проект; модели — через перевод в .glb и пороги LOD |
| `Unity/UnityGraph.cs` | **сцена или префаб Unity со всеми вложенными префабами**: раскрыты, правки поверх, заглушки сведены к объектам |
| `Unity/SceneConverter.cs` | **сцена Unity или префаб без частиц → записи нашей сцены**; `ImportSetup` — что нужно переводу; `Turns` — повороты Unity |
| `Unity/SceneContext.cs` | что видит перевод одного компонента; `IUnityPart` — перевод одного вида компонента |
| `Unity/UnityParts.cs` | свет, камера, звук, модель, MeshRenderer, частицы, туман, Cinemachine, коллайдеры, LODGroup |
| `Unity/UiParts.cs` | холст, картинка, текст, кнопка, переключатель, ползунок, ряды и столбцы, LocalizeText |
| `Unity/MenuUiParts.cs` | меню из Unity: выпадающий список, полоса прокрутки, EventTrigger, Selectable, курсор меню; её вызовы (Menu, звук, графика) → встроенные движка |
| `Unity/ButtonAnimations.cs` | кнопка с Transition = Animation: вид на каждое состояние из её Animator (цвет, значок, сдвиг текста) → `ButtonLooks` |
| `Unity/UnityParticles.cs` | Particle System → наш ParticleSystem; `ParticleLooks.cs` — материал частиц и их картинки |
| `Unity/ParticlePrefab.cs` | **префаб Unity с частицами → наш префаб**: источник поворачивается и масштабируется как в Unity |
| `Unity/UnityColors.cs` | цвета Unity → «#rrggbb», как писал редактор |
| `Unity/UnityLods.cs` | пороги LOD из .meta модели или LODGroup → настройки нашей модели |
| `Fbx/FbxReader.cs`, `Fbx/FbxNode.cs` | **своё чтение двоичного FBX** (без Autodesk SDK и без кода Blender — по описанию формата); сверено с разбором Blender на 80 её FBX |
| `Fbx/FbxToGlb.cs` | **FBX → .glb своим кодом**: узлы, сетки по материалам, материалы с картинкой; оси и единицы — как у Blender. `FbxScene` — объекты и связи, `FbxTransforms` — положение узла по формуле FBX, `FbxMesh` — многоугольники в треугольники |
| `Fbx/FbxScene.cs` | объекты FBX по номерам, кто к кому прицеплен, общие настройки (оси, единицы); `FbxProperties` — свойства объекта |
| `Fbx/FbxTransforms.cs` | положение узла по формуле FBX (сдвиг, повороты до и после, опоры), порядок углов |
| `Fbx/FbxAnimation.cs` | анимации FBX: дубли, кривые по свойствам узлов, частота кадров; снимаются покадрово |
| `Fbx/FbxSkin.cs` | скин сетки FBX: кости, их веса по точкам, где кости были при привязке |
| `Fbx/FbxMesh.cs` | сетка FBX → треугольники по материалам: нормали и UV из слоёв |
| `ObjModels/ObjToGlb.cs` | **OBJ → .glb своим кодом**: объекты, многоугольники, материалы из .mtl (папка не «Obj»: сборка путает её со своей obj) |
| `Models.cs` | **вход: модель → .glb** (команда движка `--model`): FBX и OBJ — свой код, .blend — Blender |
| `Blender.cs` | модель .fbx, .obj, .blend → .glb через установленный Blender, без окна. **Её 16.12: о Blender она не знала — FBX и OBJ переводим своим кодом (`Fbx/`), Blender остаётся запасным, пока свой не догонит; .blend — только Blender** |
| `Pictures.cs` | картинки при переносе: чтение (StbImageSharp, TIFF — LibTiff.NET под BSD; ImageSharp не берём: не бесплатна для коммерции), запись PNG, вырезка чёрного фона |
| `ComponentSchema.cs` | поля компонентов из `components.json`, который пишет движок |
| `FieldDefaults.cs` | значения по умолчанию страницы схемы (из `settings.json`, который пишет движок): недостающее дополнить |

