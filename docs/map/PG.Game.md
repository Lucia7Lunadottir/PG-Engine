# PG.Game — то, чем пользуется код игры

`engine/src/PG.Game`. Здесь всё, что видит твой скрипт: `World`, `ObjectLink`, компоненты, `Time`, `Debug`, ввод, камеры,
интерфейс, звук, узлы «Логики». Картинки здесь нет (она в `PG.Rendering`), чтения файлов сцены — тоже (`PG.Core`).

Как это связано: игра — это `World` (`Core/World.cs`), в нём объекты (ECS, Friflo). Каждый кадр мир зовёт системы
(`ISystem`) по порядку. Твои `struct … : IComponent` с методом `Update` генератор (`PG.Generators`) превращает в такие системы.
Всё, что игре нужно от остального движка (нарисовать, сыграть звук, найти путь), она просит через интерфейсы
(`IRenderControl`, `IAudio`, `INavigation`…): сам движок их выполняет, а `PG.Game` о нём не знает.

---

## Core — мир, объекты, файлы, сохранение

Сердце. Если не знаешь, где искать, — начинай отсюда.

| Файл | Что в нём |
|---|---|
| `World.cs` (494) | **мир игры**: объекты, их поиск по id, имени и тегу, создание и удаление в конце кадра, порядок систем, шаг кадра `Step`. → сюда, когда «объект не появился / не удалился / система не зовётся» |
| `WorldSwitch.cs` | включение и выключение компонентов и объектов (галочка `Enabled`, `SetActive`) — часть `World` |
| `ObjectLink.cs` (170) | **ссылка на объект**, как GameObject: `Find` (лучше один раз и запомнить), `SetActive`, `Get<T>`, `Set<T>`, место, родитель, `Send` — вызвать метод интерфейса |
| `IComponent.cs` | метка компонента: `struct Hero : IComponent` |
| `ISystem.cs` | что такое система: `Name`, `Order`, `Start`, `Run` |
| `SystemAttribute.cs` | `[System]` — правило для всех объектов с нужными компонентами |
| `Life.cs` (113) | `Awake` → `OnEnable` → `Start`, а `OnDisable` и `OnDestroy` — сразу, пока компоненты на месте. Систему пишет генератор; там же `IGizmoSystem` — для `OnDrawGizmos` |
| `Jobs.cs` | `[Heavy]` — система делится между ядрами процессора |
| `GameCode.cs` | что собрано из кода игры: компоненты, системы, методы для событий. Его наполняет генератор |
| `GameEvent.cs` | **событие** `public GameEvent OnOpen;`: что вызвать, выбирают в «Свойствах»; `Invoke()` |
| `ScriptFields.cs` | какие поля скрипта видны в «Свойствах» и как их заполнить из сцены |
| `ScriptAttributes.cs` (100) | `[Range]`, `[Tooltip]`, `[Header]`, `[Choice]`, `[TextArea]`, `[LogicNode]` — пометки для полей и узлов |
| `InspectorAttributes.cs` (144) | `[AddComponentMenu]`, `[RequireComponent]`, `[Kind]`, `[Default]`, `[OnlyWith]` — как компонент выглядит в «Свойствах» |
| `Time.cs` | `Time.deltaTime`, `timeScale`: 0 — мир стоит, интерфейс и камера идут |
| `Debug.cs` | `Debug.Log`, предупреждения и ошибки в «Консоль»; `Debug.DrawLine`, `DrawRay` |
| `DebugDraw.cs` | список отрезков-подсказок из кода игры (Debug.DrawLine, Gizmos); работает только в редакторе |
| `Gizmos.cs` | `Gizmos`: линии, лучи, каркасные шары, коробки, круги в мире, как в Unity |
| `Profiler.cs` | сколько стоит каждая часть кадра (окно «Профайлер») |
| `Coroutines.cs` (129) | корутины: `yield return new WaitForSeconds(1)` |
| `Scenes.cs` | `Scenes.Load`, `LoadAsync`, добавить и убрать сцену |
| `Application.cs` | `Application.Quit()` |
| `Layers.cs` | слои и теги: `Layer`, `Tag.Find()`, кто с кем сталкивается |
| `Prefs.cs` | `Prefs.SetInt` / `GetString` — как PlayerPrefs |
| `SaveGame.cs` (203) | сохранить и загрузить партию: места, поля кода и «Логики», павшие |
| `Files.cs` | файлы игры: `ReadAllText`, `WriteAllText` |
| `JsonUtility.cs` | объект ↔ JSON, как в Unity |
| `GameData.cs` | файлы `.pgdata` — наш ScriptableObject |
| `PrefabCopies.cs` | копии префабов используются заново: стрельба без мусора |
| `Director.cs` | Timeline объекта из кода: `self.Director.Play()` |
| `LogicTrace.cs` (122) | какие узлы «Логики» сработали — подсветка в редакторе и точки остановки |
| `PgArray.cs`, `PgValue.cs` | массивы и значения для узлов «Логики»: без падений и без мусора |

### Core/Assets — ссылки на файлы проекта

Её правило 14.12: ассет — ссылка, не строка. Каждый файл — один вид ссылки: поле `public SceneLink Next;` в «Свойствах»
становится выбором файла.

| Файл | Ссылка на |
|---|---|
| `IAssetLink.cs` | общее у всех ссылок; → сюда, когда нужен **новый вид ссылки** (образец — любой файл ниже) |
| `SceneLink.cs` | сцену `.pgscene` |
| `PrefabLink.cs` | префаб; `Instantiate(место, поворот, скорость)` |
| `ModelLink.cs` | модель glb |
| `ModelOrPrefabLink.cs` | модель или префаб в одном поле (вид дерева у Trees) |
| `MaterialAssetLink.cs` | материал `.pgmat` |
| `TextureLink.cs` | картинку |
| `ComputeShaderLink.cs` | файл вычисления на видеокарте `.pgcompute` |
| `TextureImport.cs` | настройки картинки в «Свойствах» (как Texture Import Settings) |
| `SpriteSliceRow.cs` | спрайт, вырезанный из картинки в «Редакторе спрайтов»: имя, кусок, опора (в её `.meta`) |
| `AudioClipLink.cs` | звук |
| `VideoLink.cs` | ролик |
| `FontLink.cs` | шрифт |
| `TimelineLink.cs` | Timeline `.pgtimeline` |
| `AnimatorControllerLink.cs` | контроллер аниматора |
| `AnimationClipLink.cs` | клип анимации (.anim, .pganim, клип из .glb) — движение состояния «Аниматора» |
| `UiPageLink.cs` | страницу интерфейса html |
| `VfxLink.cs` | граф VFX `.pgvfx` |

---

## Math — числа, векторы, цвет

| Файл | Что в нём |
|---|---|
| `Transform.cs` | компонент `Transform`: место, поворот, размер, `Forward`, `Right` |
| `VectorMath.cs` (139) | `Vector3.up`, `v.normalized`, `Quaternion.Euler`, `LookRotation` — привычное из Unity |
| `Circle.cs` | круг на земле: `Circle.Point(центр, радиус, угол)`, `Circle.Angle`, направление по кругу |
| `Mathf.cs` (108) | `Mathf.Lerp`, `Clamp`, `SmoothDamp`… |
| `Random.cs` | `Random.Range`, `insideUnitSphere`; можно из многопоточных систем |
| `Color.cs` | цвет: `Color.red`, `Color.Hex("#ff8800")`, `Lerp` |

---

## Look — что видно: свет, меши, интерфейс, физика из кода

Это «руль» для кода игры. Само рисование — в `PG.Rendering`; здесь только то, что скрипт может попросить.

| Файл | Что в нём |
|---|---|
| `Renderer.cs` (119) | материал объекта из кода: `Renderer.Set(lamp, "Color", …)`, `SetMaterial`, `SetMesh`; первая правка даёт объекту личную копию материала |
| `Light.cs` | свет объекта из кода: `self.Light.Intensity = 3` |
| `MeshData.cs` | меш из кода: вершины и треугольники — процедурный мир |
| `ComputeShader.cs` | вычисление на видеокарте: файл `.pgcompute`, числа, буферы, `Dispatch` |
| `ComputeBuffer.cs` | массив float4 для вычисления: `SetData`, `Read`, `GetData` (на пару кадров позже) |
| `Shader.cs` | `Shader.SetGlobalFloat/Color/Vector` — общие числа шейдеров на всю сцену |
| `GameTexture.cs` | общее у картинок из кода: размер, ключ для движка, `Link`, `Dispose` |
| `RenderTexture.cs` | камера в картинку: с места объекта, обзор, вкл/выкл |
| `Texture2D.cs` | картинка из кода: пиксели, `Apply`, `Load` пикселей файла, `Link` |
| `Lines.cs` | `Lines.Set(self, points)` — точки компонента LineRenderer (луч, верёвка, путь) |
| `MeshInstances.cs` | тысячи копий модели без объектов сцены: лес, камни, стая |
| `Particles.cs` | `Particles.Play / Stop / Emit` |
| `Vfx.cs` | граф VFX из кода: `Play`, `Send`, `Set` |
| `Video.cs` | ролик на весь экран или в сцене |
| `Physics.cs` (142) | `Velocity`, касания (`Touched`, `OnTriggerEnter`), лучи и шары из кода: `Physics.Raycast`, `SphereCast`, `OverlapSphere`. Сама физика — `PG.Physics` |
| `Ui.cs` | интерфейс игры из кода: `Ui.SetText("#score", "100")`, `SetProgress`, `Show`, `Ui.Find`, свободный курсор, «Назад» (`Ui.BackPressed`) |
| `UIDocument.cs` | `rootVisualElement` страницы объекта — как UIDocument в Unity |

---

## Canvases — холст интерфейса (как UGUI)

| Файл | Что в нём |
|---|---|
| `RectTransform.cs` | `RectTransform` (якоря, размер, поворот) и `Canvas` (экран, масштаб, `OnBack`) |
| `Graphics.cs` (173) | `Image` (простая, растянутая по краям, заливкой), `Text`, `Shadow`, `Outline`, `Mask` |
| `Controls.cs` (208) | кнопка (`OnClick`), `Toggle`, `Slider`, `InputField`, `Dropdown` (у них `OnChange`), вкладки `TabBar`, прокрутка `ScrollRect` |
| `MenuParts.cs` | для меню и настроек из Unity: `Scrollbar` (полоса прокрутки у `ScrollRect`), `EventTrigger` (наведение, выбор, Submit, Cancel), `MenuCursor` (курсор, пока меню открыто), списки `ScreenModeList` и `ResolutionList` |
| `PauseMenu.cs` | **меню паузы**: действие Pause (или Esc и Start) открывает страницу паузы, время стоит, курсор свободен; вызовы `PauseMenu.Resume/Open/Toggle` |
| `ButtonLooks.cs` | вид кнопки по состояниям (обычная, под мышью, выбрана, нажата, выключена), как аниматор кнопки в Unity |
| `Layouts.cs` (130) | группы раскладки: ряд, столбик, сетка (`LayoutGroup`) |

Страницы HTML (`UiDocument`) — не здесь: их раскладывает `PG.Ui`, а показывает игра (`PG.EditorHost/Play/PlayUi.cs`).

---

## Inputs — управление (как Input System)

| Файл | Что в нём |
|---|---|
| `InputActions.cs` | **все действия игры**: карты, включены ли, что нажато сейчас. → сюда, когда «действие не срабатывает» |
| `InputAction.cs` | одно действие: его значение и кнопка за кадр |
| `InputBinding.cs` (122) | чем вызывать действие: клавиша, стик, «WASD как стик» |
| `InputGesture.cs` (145) | как нажимать: удержание, двойное нажатие (Interactions) |
| `InputProcessors.cs` (108) | что сделать со значением: масштаб, инверсия, мёртвая зона (Processors) |
| `InputDefaults.cs` | общие числа из «Настроек»: мёртвая зона стиков и другие |
| `InputSnapshot.cs` | что нажато на всех устройствах: `Key/W`, `Pad/South`… |
| `InputControls.cs` (121) | список всех устройств и их кнопок — для окна «Управление» |
| `InputRebinds.cs` | переназначить клавишу прямо в игре (меню настроек) |
| `ButtonControl.cs` | кнопка за кадр: `Pressed`, `Held`, `Released`, `Performed` |
| `Controls.cs` | из кода: включить карту, подпись кнопки для подсказки |
| `ControlNames.cs` | как назвать кнопку для игрока: «A», «✕», «Пробел» |
| `IGameInput.cs` | ввод одной `struct` на весь кадр (`InputValue<T>`) |

---

## Locomotion — герой: ходьба, прыжок, полёт

Перенесено из World without Time. Всё вместе собирает `LocomotionSystem`.

| Файл | Что в нём |
|---|---|
| `LocomotionSystem.cs` | **каждый кадр по очереди** зовёт части героя и один раз двигает его. → сюда, когда «герой странно двигается» |
| `CircleMotion.cs` | **обход по кругу**, как волки вокруг добычи: компонент, система и `wolf.CircleAround(hero, 4, 3)` / `StopCircling()` |
| `CharacterController.cs` (118) | проводит героя по миру: за кадр собирает, куда сдвинуться, и двигает один раз; ступеньки, кручи, стены |
| `CharacterBody.cs` | рост, радиус, куда смотрит «перед» модели |
| `Characters.cs` | какие бывают герои (от третьего и первого лица) и какие части героя (прыжок, рывок, полёт…) подключаются к игре |
| `Movement.cs` (142) | ходьба, бег, поворот |
| `JumpController.cs` | прыжок; долгое нажатие — большой прыжок |
| `DashController.cs` | рывок |
| `GravityCharacter.cs` | тяжесть, падение, «время койота» |
| `FlyController.cs` (258) | полёт пегаса: парение, взлёт, пике |
| `FlyController.Flight.cs` (149) | полёт: кнопка парения, разгон |
| `FlyController.Camera.cs` | полёт: высота по наклону камеры |
| `HeroView.cs` | взгляд героя: поворот камеры мышью и стиком |
| `MovementCameraFOV.cs` | угол обзора шире на бегу |
| `Ground.cs` | поверхность: скользкая, медленная (`GroundSurface`), зона «не бегать» |
| `MovementEnableBehaviour.cs` | скрипт состояния аниматора: во время удара герой только поворачивается |
| `Angles.cs` | углы поворота: разница, плавный доворот |

---

## TwoD — готовые герои 2D

| Файл | Что внутри |
|---|---|
| `PlatformerMovement2D.cs` | компоненты `PlatformerMovement2D` (бег, прыжок) и `TopDownMovement2D` (вид сверху) |
| `Physics2D.cs` | лучи и круги 2D: `Raycast`, `CircleCast`, `OverlapCircle`, `OverlapPoint` в плоскости игры |
| `Body2D.cs` | тело 2D-объекта по Collider2D: половина размера, сдвиг, ноги, доля силы тяжести |
| `NavAgent2D.cs` | агент 2D (`SetDestination`, `Follow`), `Nav2D` из кода и `INavigation2D` |
| `SpriteRendererLink.cs` | `self.SpriteRenderer` из кода: картинка, кусок, цвет, `SortingOrder`, отражения |
| `Movement2DSystem.cs` | каждый кадр: управление → скорость `Rigidbody2D`, зеркало по ходу, строка `SpriteAnimation`. → сюда, когда «герой 2D странно двигается» |

## Animations — аниматор, кости

| Файл | Что в нём |
|---|---|
| `Animator.cs` (151) | параметры аниматора из кода: `Set`, `Get`, какое состояние играет |
| `StateMachineBehaviour.cs` | скрипт состояния (`OnStateEnter`…) — вешается в окне «Аниматор» |
| `AnimationEvent.cs` | событие в клипе → метод компонента |
| `Rigging.cs` (121) | кто чью позу правит (IK, пружины) и в каком порядке |
| `RigComponents.cs` (153) | предмет у кости, пружинные кости (хвост, грива), их столкновения |
| `BoneGoals.cs` | `FootIK` — ноги на землю; цели для костей: дотянуться, посмотреть |
| `Ragdoll.cs` | компонент `Ragdoll`: тряпичная кукла; капсулы — `PG.Physics/Ragdolls.cs` |

---

## Cameras — камеры (как Cinemachine)

| Файл | Что в нём |
|---|---|
| `CameraDirector.cs` | **какая камера сейчас главная** и плавный переход между камерами |
| `MainCamera.cs` | камера игрока для кода: `WorldToScreenPoint`, `ScreenToWorldPoint`, `ViewportToWorldPoint`, луч, «видна ли точка» |
| `VirtualCamera.cs` (159) | виртуальная камера: как следует, куда смотрит, тряска, переходы |
| `CameraRig.cs` (335) | сами движения камеры: орбита, третье лицо, мёртвая зона, сплайн. Самый большой файл папки |
| `CameraManager.cs` | менеджер: лучший вид, по состоянию аниматора, по очереди, смесь по весам (`Mix`) |
| `CameraWorld.cs` | что камера знает о мире: где объект, размер, луч против стен |
| `CameraImpulse.cs` | толчок камеры от взрыва: `CameraImpulse.At(место, сила)` |
| `Cameras.cs` | подключение камер к игре и система толчков |

---

## Sounds — звук

| Файл | Что в нём |
|---|---|
| `AudioSource.cs` (176) | компонент `AudioSource`: звук, громкость, 3D, затухание |
| `Audio.cs` | звук из кода: `Audio.Play(Hit)`; что звучит из Timeline. Сам звук — `PG.Audio` |

---

## Vehicles — машины

| Файл | Что в нём |
|---|---|
| `WheelCollider.cs` | компонент `WheelCollider`: колесо с пружиной, мотор, тормоз, руль; что с колесом сейчас. Расчёт — `PG.Physics/Wheels.cs` |

---

## Languages — языки игры

| Файл | Что в нём |
|---|---|
| `Localization.cs` (111) | текущий язык, `Localization.Get("menu.start")`, смена языка |
| `LanguageComponents.cs` | `LocalizeText`, `LocalizeImage`, `LanguageList` — компоненты для холста |

---

## Navigation — путь для врагов

| Файл | Что в нём |
|---|---|
| `NavAgent.cs` (114) | агент: идёт к цели в обход стен; `SetDestination` |
| `Nav.cs` | из кода: путь, ближайшая точка, случайная точка. Сам поиск — `PG.Navigation` |

---

## Terrains

| Файл | Что в нём |
|---|---|
| `Terrain.cs` (189) | земля из кода в игре: копать, поднимать, красить — меняются картинка, физика и путь |

---

## Turns — пошаговая игра

| Файл | Что в нём |
|---|---|
| `Turns.cs` (148) | кто сейчас ходит, команды, `Turns.End()` |
| `TurnSystem.cs` | ведёт ходы: первый ход, следующий, сколько осталось |
| `Grid.cs` (150) | сетка: клетки, место ↔ клетка |
| `GridPaths.cs` (162) | пути по сетке с ценой и подсветка клеток |
| `GridRules.cs` (124) | цена клетки (болото, `GridCost`), стены (`GridBlocker`), видно ли одну клетку из другой (`CanSee`) |
| `Pointer.cs` | куда показывает курсор в мире — выбрать клетку или юнита; `Flat` — точка в плоскости 2D, `Down` — кнопка нажата |

---

## Settings — страницы «Настроек проекта» и настройки файлов

Описание полей: что видно в «Настройках» и «Свойствах». Сам движок читает их в других частях.

| Файл | Что в нём |
|---|---|
| `GameSettings.cs` | страница «Game» |
| `InputSettings.cs` | страница «Управление: настройки» |
| `QualitySettings.cs` | страница «Quality»: тени, сглаживание |
| `PlayerOptions.cs` | что игрок выбрал в меню игры поверх «Настроек» проекта: громкость (и в децибелах), тени, LOD, масштаб рендера, обработка, VSync, полный экран, разрешение; вызовы событий «Settings.…» |
| `SplashSettings.cs` | заставка при запуске игры |
| `MaterialFields.cs` (281) | поля материала `.pgmat` в «Свойствах» → сюда, когда нужно **новое поле материала** |
| `ModelFields.cs` (108) | настройки модели: размер, LOD, кости |

---

## Components — как компоненты выглядят в «Свойствах»

64 файла, по одному на компонент: `Light.cs`, `Clouds.cs`, `Light2D.cs`, `Bone2D.cs`, `SpriteSkin.cs`, `Edge.cs`, `SpriteRenderer.cs`, `Tilemap.cs`, `SpriteAnimation.cs`, `Rigidbody2D.cs`, `Collider2D.cs`, `LineRenderer.cs`, `TrailRenderer.cs`, `OrbitModifier.cs`, `Storyboard.cs`, `Decal.cs`, `ReflectionProbe.cs`, `Collider.cs`, `ParticleSystem.cs` (293)… В каждом — поля, значения по
умолчанию и когда поле видно. Это описание для «Свойств», а работает компонент в других местах (свет — в `PG.Rendering`,
физика — в `PG.Physics`).

→ Сюда, когда нужно **новое поле у встроенного компонента** или поменять его значение по умолчанию.

`Components/Presets/` — готовые наборы значений (кнопки «День / Закат / Ночь» над полями): `SkyPresets.cs`,
`PostProcessingPresets.cs`, `VolumetricFogPresets.cs`, `ParticleSystemPresets.cs`.

---

## Graphs — свои виды графов (диалоги, квесты, свои)

Как написать свой граф — docs/GRAPHS.md.

| Файл | Что в нём |
|---|---|
| `GraphAttributes.cs` | `[GraphKind("Диалог")]` у класса графа, `[Node("Реплика")]` у узла, `[Input]`/`[Output]` у полей-кружков, `Flow` — белый провод |
| `NodeGraph.cs` | `NodeGraph` (узлы, провода, `First<T>`, `All<T>`, `Find`), `GraphNode` (`Follow` по проводу), чтение файла графа; группы: `InGroup`, `Inside(group)` |
| `GraphLayer.cs` | слой графа: несколько графов в одном файле (`graph.Layers`, `node.Layer`, `layer.As<T>()`) |
| `WireFields.cs` | поля провода: вложенный класс вида-наследник `WireFields`; в игре `wire.As<T>()` (переход «Аниматора», шаг квеста) |
| `GraphLink.cs` | `GraphLink<T>` — поле компонента со ссылкой на файл графа; `GraphStore` — прочитанные графы мира; `GraphKinds` — расширение файла вида |
| `GraphPorts.cs` | провода, которых нет среди типов C#: `AnyValue`, `ShaderVector2`, `ShaderVector3`, `ShaderTexture`, `PassThrough`, `ParticleStream`, `ValueList` |
| `Shader/` | **Shader Graph на этом же API**: `ShaderNodeGraph.cs` (вид, вкладка Shader Graph) и по файлу на узел в папках `Input`, `Math`, `Procedural`, `Screen`, `Texture`, `Vector`, `Output`. В код шейдера переводит `PG.Core/Graphs/ShaderGraph.cs` |
| `Vfx/` | **VFX Graph на этом же API**: `VfxNodeGraph.cs` (вид, вкладка VFX Graph) и по файлу на узел (`Flow`, `Force`, `Shape`, `Particle`, `OverLife`, `Input`, `Math`, `Vector`, `Output`). В шейдер частиц переводит `PG.Core/Graphs/VfxWriter.cs` |
| `Animator/` | **«Аниматор» на этом же API**: `AnimatorGraph.cs` — вид (.pgcontroller): параметры графа, слой (вес, маска), State, Group, Entry, Any State, Exit, переход-провод с условиями. Читает `PG.Core/Animation/GraphControllerReader.cs`; старый вид переводит `editor/pg_editor/core/anim/controller_graph.py` |
| `Logic/` | **«Логика» на этом же API**: `LogicNodeGraph.cs` (вид, вкладка «Логика»), `LogicAttributes.cs` (что узел пишет в C#: `[LogicCode]`, `[LogicExpression]`, `[LogicEvent]`, `[LogicValue]`…) и по файлу на конструкцию (`Actions`, `Animation`, `Arrays`, `Components`, `Events`, `Files`, `Flow`, `Grid`, `Interfaces`, `Maps`, `Objects`, `Scenes`, `Turns`, `Types`, `UI`, `Values`). Узлы-методы — в `Logic/Nodes`. Собирает в C# `PG.LogicGraph` |

---

## Behaviours — ИИ «Поведение» (машина состояний)

Справка — docs/AI.md.

| Файл | Что в нём |
|---|---|
| `BehaviourGraph.cs` | вид графа «Поведение» (.pgbehavior): Начало, Состояние, Переход; что делать (`BehaviourAction`) и когда (`BehaviourCondition`) |
| `Behaviour.cs` | компонент: файл, цель, зрение; текущее состояние; регистрация (NavAgent добавляется сам) |
| `BehaviourSystem.cs` | каждый кадр: переходы, потом дело состояния через NavAgent; зрение лучом |

---

## Dialogues — диалоги и флаги сюжета

Справка — docs/DIALOGUES.md.

| Файл | Что в нём |
|---|---|
| `DialogueGraph.cs` | вид графа «Диалог» (.pgdialogue): Начало, Реплика, Выбор, Ответ, Условие, Поставить флаг, Событие, Другой диалог, Конец |
| `Conversation.cs` | идущий разговор: сам проходит флаги, условия, события; стоит на реплике или выборе |
| `Dialogues.cs` | разговоры из кода (`Dialogues.Start`, `Current`, события) и регистрация |
| `Talk.cs` | компоненты: `Talk` — с объектом можно поговорить, `DialogueBox` — окно диалога |
| `DialogueSystem.cs` | заговорить рядом по Interact, листать реплики, заполнять страницу окна диалога |
| `Story.cs` | флаги сюжета: общие для диалогов, «Поведения», «Логики» и кода |

---

## Logic/Nodes — узлы «Логики»

86 файлов, **один узел — один файл** (её решение 14.12). Узел — обычный метод C# с `[LogicNode("Группа")]`. Группа узла
в поиске — это папка:

| Папка | Узлы |
|---|---|
| `Actions/` | `Log`, `TimeScale` |
| `Animation/` | `AnimState` |
| `Behaviour/` | `SendBehaviourEvent`, `BehaviourState` («Поведение», docs/AI.md) |
| `Dialogue/` | `StartDialogue`, `IsTalking`, `StoryFlag`, `SetStoryFlag` (docs/DIALOGUES.md) |
| `Files/` | читать, писать, дописать, удалить файл, список файлов, `ToJson` |
| `Grid/` | пошаговка: путь, видимость, дальность, клетка под курсором, туман |
| `Math/` | сложить, вычесть, умножить, разделить, сравнить, `And`, `Or`, `Not`, `Sin` |
| `Navigation/` | идти к точке, за объектом, остановиться, дошёл ли |
| `Objects/` | найти, включить, удалить объект, его место, имя, цвет, расстояние |
| `Scenes/` | загрузить, добавить, убрать сцену, перезапустить, сохранить, выйти |
| `Timeline/` | играть, пауза, стоп, время, скорость |
| `Turns/` | ход: чей, сколько осталось, закончить |
| `UI/` | текст, заливка, ползунок, свободный курсор |
| `Values/` | `ToNumber`, `Vector3` |

→ **Новый узел:** новый файл в нужной папке по образцу соседа. Конструкции (`Branch`, `ForEach`, события) — не здесь,
а в `Graphs/Logic` (вид графа «Логика» на общем API). Подробно — `../LOGIC.md`.
