# Логика (Blueprint)

Граф вместо кода, как Blueprint в Unreal и Visual Scripting в Unity. Но граф **не выполняется по узлам**: при
сохранении он собирается в обычный компонент C# (`Scripts/Logic/Имя.cs`), поэтому работает так же быстро, как код
руками. Собранный файл можно открыть и почитать — это хороший способ учить C#.

## Как сделать

1. На вкладке **«Логика»** нажми **＋ Новая логика** и дай имя — оно станет именем компонента. Или в «Проекте»
   правая кнопка → **Новая логика (Blueprint)**, потом двойной щелчок по файлу. Если начала рисовать без файла,
   «Собрать» сама спросит имя и положит граф в `Logic/Имя.pglogic`.
2. Начни с события: `OnStart` (один раз), `OnUpdate` (каждый кадр), `OnButton` (кнопка из «Управления»).
   Пробел или правая кнопка — поиск узлов, можно по-русски: «если», «вращать», «включить объект».
3. От события **белым проводом** — действия по порядку. **Цветные** провода — значения: тяни от кружка к кружку.
   Вход без провода берёт число из «Свойств» узла: щёлкни узел, и его поля — справа в «Свойствах».
4. Нажми **▶ Собрать** вверху. Это всё сохранение: граф сохранится, соберётся в C# и соберутся скрипты.
   Рядом с кнопкой напишет: «Собрано: компонент Имя — выдели объект → Добавить компонент → Имя».
5. Выдели объект → **Добавить компонент** → имя логики. **F5**.

## Переменные

Справа панель **«Переменные»** и кнопка **＋ Переменная**. Щёлкни переменную — её имя (`Name`), тип (`Type`) и значение
правятся в «Свойствах». Переменная становится **полем компонента** в «Свойствах» объекта: у каждого объекта своё значение.
Перетащи узел переменной в граф — точнее, она уже лежит в графе: тяни от её кружка `Value` туда, где нужно значение.

| Type | Что это |
|---|---|
| `float`, `bool`, `Vector3`, `Color`, `Text` | число, да/нет, три числа, цвет, текст |
| `Object` | **другой объект сцены**. В «Свойствах» объекта с логикой у поля — выбор объекта, можно перетащить из «Иерархии» |

## Другие объекты

Узлы группы **Objects**: `Self` (этот объект), `ObjectPosition`, `SetObjectPosition`, `SetActive` (включить или
выключить), `Destroy`, `SetObjectColor`, `Distance`. Вход `Target` без провода — этот же объект; подключи переменную
типа `Object` — будет тот, что выбран в «Свойствах». Пример: дверь исчезает, когда пони ближе двух метров —
`OnUpdate → Branch(Distance(Self, Door) < 2) → SetActive(Door, false)`. Объект можно подключить прямо туда, где
нужно место (`Distance`, `Move`…): возьмётся его место. `FindObject` — найти по имени, `ObjectName`, `Exists`.

## Касания (триггеры)

`OnTriggerEnter`, `OnTriggerStay`, `OnTriggerExit` — зона: у Collider объекта включи `IsTrigger`.
`OnCollisionEnter`/`Stay`/`Exit` — удар о твёрдое. Выходы: `Other` — кто коснулся (объект, его можно подключить
куда угодно), `Point` — где. Чтобы касание случилось, у одного из двух должен быть RigidBody (docs/PHYSICS.md).

## Компоненты

`HasComponent` (есть ли, как `TryGetComponent`), `AddComponent`, `RemoveComponent` — в поле `Component` имя
компонента: свой C#, другая логика или встроенный (`RigidBody`…). `GetField` / `SetField` — прочитать и записать поле
компонента (`Component` + `Field`), как `GetComponent<Health>().Value`. Добавление и удаление случаются в конце кадра.

## Свои методы и события

- **Method** (группа Events) — начало своего метода, имя в поле `Name`. Метод public: в «Свойствах» другого объекта,
  у его события, **＋ Что вызвать** → перетащи этот объект → выбери метод. `Takes` — какое одно значение он принимает
  (выход `Value`).
- **Call** — вызвать свой метод из этого же графа (провод в `Value` — передать значение).
- Переменная типа **Event** — своё событие, как UnityEvent: в «Свойствах» объекта к нему добавляют, что вызвать.
  Узел **Invoke** (поле `Name` — имя переменной) его запускает. Так кнопка открывает дверь: у кнопки
  `OnTriggerEnter → Invoke(Pressed)`, у её события `Pressed` — дверь, метод `Open`.

## Ждать, создавать, сцены

- **Delay** — подождать `Duration` секунд игрового времени, потом `Completed`. Из `OnUpdate` можно звать каждый кадр:
  пока ждёт, второй не встаёт (как Delay в Blueprint) — так делается «раз в полсекунды». После Delay уже нет
  касания (`Other`) и кнопки — нужное сохрани в переменную до него.
- **Spawn** — копия префаба: переменная типа `Prefab` (файл `.pgprefab` перетаскивают в «Свойствах»), её имя — в поле
  `Prefab`, вход `Position`. Выход `Spawned` — новый объект.
- **Сцены:** `LoadScene` (перейти), `AddScene` (добавить поверх, Additive), `UnloadScene`, `RestartScene`,
  `QuitGame`, `CurrentScene`. Поле `Scene` — имя файла сцены без `.pgscene`.

## Отладка: что сработало

Открой граф на вкладке «Логика» и запусти игру: сработавшие узлы вспыхивают жёлтой рамкой и за полсекунды гаснут,
то, что работает каждый кадр, горит постоянно. Значения смотри узлом `Log` — он пишет в «Консоль».
Устроено так: у собранного компонента массив отметок по узлу (`LogicTrace.cs`), игра раз в 0,15 с говорит редактору,
какие отметились. В собранной игре строки не печатаются; отметки стоят около 5 % на самой простой логике
(10 000 объектов: 0,157 мс против 0,149 мс).

## Скорость

Граф не исполняется по узлам: он собирается в обычный C#, тот же, что написала бы руками. Замер 10.12
(`engine/tests/PG.Game.Tests/LogicSpeedTests.cs`, i7-13620H, 10 000 объектов с `OnUpdate → Turn`, без отрисовки):
**логика 0,15 мс на кадр, руками 0,15 мс** — одинаково.

- `Update` появляется, только если в графе есть `OnUpdate` или `OnButton`. Граф из одних `OnStart`, касаний и
  методов в кадре не стоит ничего.
- `OnStart` — настоящий `Start` движка: один раз, когда объект появился (или компонент добавили через `AddComponent`).
- Метод берёт у движка только то, что граф трогает: без `Self` не платим за поиск объекта.
- Дорого то же, что дорого в C#: `FindObject`, `ObjectsWithTag` каждый кадр. Найди один раз в `OnStart` и положи в
  переменную.

## Интерфейсы (как в C#)

Интерфейс — обещание «я умею»: список методов без тела. Пример: `IInteractable` с методом `Interact`. Дверь
открывается, сундук отдаёт вещь, NPC говорит — у каждого свой `Interact`. Тот, кто зовёт, не знает, кто перед ним:
он шлёт объекту «Interact», ответят те, кто умеет, остальные промолчат. (В Unreal это называется Blueprint Interface.)

1. Справа на вкладке «Логика», под переменными: **＋ Интерфейс**, имя (`IInteractable`). Ниже — его методы:
   имя и какое одно значение принимает (`Takes`). Лежит в `Logic/IInteractable.pginterface`.
2. Открой логику двери и поставь галочку **«Этот граф реализует»** — в графе появится узел `Implements`.
   Нарисуй узел `Method` с именем `Interact` — что делать. Не нарисуешь — метод будет пустым.
3. У того, кто зовёт: `SendMessage` (поля `Interface`, `Method`, вход `Target` — кому, `Value` — что передать).
   `DoesImplement` — умеет ли объект. Вызов случается в конце кадра, как события.

Интерфейс собирается в обычный C#: `Scripts/Logic/IInteractable.cs`. Свой скрипт может его реализовать —
`public partial struct Chest : IComponent, IInteractable` — и SendMessage найдёт его так же.
Из кода: `target.Send("IInteractable", "Interact")`, `target.Implements("IInteractable")`.

## Интерфейс игры (UI)

- Холст (Canvas): `SetUiText` (надпись), `SetFill` (картинка с `Type` = Filled: полоса здоровья), `SetSlider`,
  `SliderValue`. Вход `Target` — объект-элемент (переменная `Object`). Показать или спрятать панель — `SetActive`.
- Страница HTML: `PageText`, `PageProgress`, `PageShow` (поле `Selector`: `#id` или `.class`), `CursorFree`.
- Кнопка: у её `On Click` в «Свойствах» **＋ Что вызвать** → объект с логикой → твой `Method`. У HTML-кнопки
  `onclick="Имя"` зовёт метод логики на том же объекте.

## Навигация и анимация

- **Navigation** (объекту нужен `NavAgent`, сцене — запечённая карта, docs/NAVIGATION.md): `MoveTo` (как
  SetDestination), `StopAgent`, `FollowObject`, `Arrived`, `RemainingDistance`, `RandomPlace` (случайное проходимое
  место — для прогулок), `NearestPlace`.
- **Animation** (объекту нужен `Animator`, docs/ANIMATION.md): `AnimSetFloat`, `AnimSetBool`, `AnimSetTrigger`,
  `AnimGetFloat`, `AnimState`, `AnimPlayAction` (действия 1–3), `AnimLookAt` (кость смотрит на точку), `AnimReach` (IK).
- Вход `Target` без провода — этот же объект. Пример патруля: `OnUpdate → Branch(Arrived) → MoveTo(RandomPlace(Self, 10))`.

## Кнопки

`OnButton` берёт действие из «Управления» (`Input.pginput`), а не клавишу: переназначила клавишу или подключила
геймпад — логика не меняется. `When`: `Pressed` — один раз в кадр нажатия, `Released` — в кадр отпускания,
`Held` — каждый кадр, пока держат. Как started/canceled у InputAction, только без подписки: движок сам проверяет
каждый кадр, отписываться не нужно. Ось (стик, WASD) — `MoveInput`.

## Массивы и циклы

- Переменная типа `float[]`, `bool[]`, `Text[]`, `Vector3[]`, `Object[]` — массив. В «Свойствах» объекта это
  список: **＋ Добавить**, у объектов — перетащить из «Иерархии».
- **ForEach** — для каждого элемента: `Body` выполняется на каждом, `Item` — элемент (объект можно подключать туда,
  где нужно место), `Index` — его номер, `Completed` — после всего.
- **ForLoop** — от `First` до `Last` включительно, `Index` — текущее число. **While** — пока `If` правда
  (не больше 100 000 кругов, чтобы ошибка не повесила игру). **Break** — выйти из цикла.
- Узлы группы **Arrays**: `Length`, `GetItem` (номер за краем — пустое значение, не ошибка), `Contains`,
  `ArrayAdd`, `ArrayRemove`, `ArrayRemoveAt`, `ArrayClear` (поле `Name` — имя переменной-массива).
- `ObjectsWithTag`, `ObjectsNamed` — массив объектов сцены, как `FindGameObjectsWithTag`.

В своём C# то же: поле `public ObjectLink[] Targets;` — список в «Свойствах»; `PgArray.With`, `PgArray.At`.

## Провода

| Провод | Что значит |
|---|---|
| белый (`Do`, `Then`, `True`…) | порядок: что делать после чего |
| цветной | значение: число, да/нет, вектор, цвет, текст |

Вход без провода берёт число из «Свойств» узла.

## Узлы

| Группа | Узлы |
|---|---|
| События — начало цепочки | `OnStart` (один раз), `OnUpdate` (каждый кадр), `OnButton` (кнопка из «Управления»: Pressed, Released, Held), касания `OnTrigger…`/`OnCollision…`, `Method` |
| Порядок | `Branch` (если), `Sequence` (сначала одно, потом другое), `ForEach`, `ForLoop`, `While`, `Break`, `Call`, `Invoke` |
| Интерфейсы | `Implements`, `SendMessage`, `DoesImplement` |
| UI | `SetUiText`, `SetFill`, `SetSlider`, `SliderValue`, `PageText`, `PageProgress`, `PageShow`, `CursorFree` |
| Массивы | `Length`, `GetItem`, `Contains`, `ArrayAdd`, `ArrayRemove`, `ArrayRemoveAt`, `ArrayClear`, `ObjectsWithTag`, `ObjectsNamed` |
| Компоненты | `HasComponent`, `AddComponent`, `RemoveComponent`, `GetField`, `SetField` |
| Действия | `Log`, `Move`, `SetPosition`, `Turn`, `SetColor`, `SetVariable`, `TimeScale` |
| Объекты | `Self`, `ObjectPosition`, `SetObjectPosition`, `SetActive`, `Destroy`, `SetObjectColor`, `Distance`, `FindObject`, `ObjectName`, `Exists` |
| Значения | `Variable` (поле компонента в «Свойствах»), `Float`, `Bool`, `Vector3`, `Text`, `DeltaTime`, `TotalTime`, `Position`, `Forward`, `MoveInput`, `ButtonHeld` |
| Математика | `Add`, `Subtract`, `Multiply`, `Divide`, `Sin`, `Compare`, `And`, `Or`, `Not` |

**Свой узел — без программирования движка:** допиши его в `editor/pg_editor/data/logic_nodes.json`. В шаблоне `code`
или `expr`: `$Порт` — значение входа, `%Поле` — текст поля как есть. Пример — узел `Move`.

## Пока нет

Узла ожидания (Delay), дерева поведения ИИ и Story Graph — они встанут на этот же
редактор и этот же сборщик.

## Где код

| Что | Файл |
|---|---|
| узлы | `editor/pg_editor/data/logic_nodes.json` |
| граф → выражения | `editor/pg_editor/core/logic_code.py` |
| из чего компонент: поля, Update, касания, методы | `editor/pg_editor/core/logic_component.py` |
| интерфейсы: файл и C# | `editor/pg_editor/core/logic_interfaces.py`, панель — `panels/logic/interfaces.py` |
| в движке | `ObjectLink.Send`/`Implements`, `GameCode.AddInterface` (генератор) |
| граф → C# | `editor/pg_editor/core/logic_code.py` |
| файлы `.pglogic`, куда пишется C# | `editor/pg_editor/core/logic_files.py` |
| вкладка | `editor/pg_editor/app/logic.py`, `editor/pg_editor/panels/logic/` (тот же редактор графов, что у шейдеров) |
