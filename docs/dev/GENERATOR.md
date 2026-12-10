# Генератор: как struct становится компонентом

> Незнакомое слово — в [Словаре](../start/WORDS.md). Впервые меняешь движок — сначала [Новое свойство за руку](../start/FIRST_PROPERTY.md).

Пишешь `public partial struct Door : IComponent { public float Angle; void Update(ref Transform t) {…} }` —
и дверь появляется в «Добавить компонент», поле `Angle` видно в «Свойствах», а `Update` зовётся каждый кадр.
Это делает `engine/src/PG.Generators`: при сборке он читает код игры и дописывает за тебя код подключения.

Зачем генератор, а не отражение (reflection) во время игры: так нет поиска по типам при запуске, нет упаковки
struct в object в кадре, и ошибки видны при сборке, а не посреди игры.

## Что он смотрит

`GameCodeGenerator.cs` берёт только две вещи (обход всего кода большого проекта добавлял к сборке секунды):

- `struct` с интерфейсом `IComponent` → компонент (`ComponentModel.cs`), его методы `Update`, касания и жизненный цикл → системы (`UpdateModel.cs`, `SystemModel.cs`);
- статические методы с `[System]` → отдельные системы (`SystemModel.cs`);
- `struct` с `IGameInput<T>` → чтение управления.

Всё найденное попадает в один класс `PG.Generated.GameCodeList.Fill(GameCode code)`. Движок при загрузке игры
вызывает его (`GameCode.Load`) — и узнаёт компоненты, системы, методы для событий и интерфейсы.

## Компонент: чтение полей

Для каждого открытого поля генератор пишет строку чтения из файла сцены через `ComponentReader`:

| Тип поля | Как читается | В «Свойствах» (`Link/Describer.cs`) |
|---|---|---|
| `float`, `int`, `bool`, `Vector3` | `r.Float`, `r.Bool`, `r.Vector` | число, галочка, три числа |
| `string` (с `[Asset("png")]` — файл) | `r.Text` | строка или выбор файла |
| `enum` | `Enum.TryParse` | выпадающий список |
| `Color` | `r.Color` | цвет |
| `ObjectLink`, `PrefabLink`, `DataLink<T>` | по id или пути | объект или файл |
| `GameEvent` | `GameEvent.Read` | список «＋ Что вызвать» |
| `float[]`, `bool[]`, `string[]`, `Vector3[]`, `ObjectLink[]` | `r.List(…)` по строкам `{"Value": …}` | список с «＋» |

Поле другого типа — ошибка сборки `BadField` с именем поля (`Problems.cs`). `[HideInInspector]` — не показывать
и не читать, `[Range(a, b)]` — ползунок, `[Header("…")]`, `[Tooltip("…")]` — как в Unity.

### Как добавить новый тип поля

Пример — массивы (коммит `ff7824a`). Нужно три места, и все три — в одном коммите:

1. **Чтение** — `ComponentModel.Create`: ветка `else if` для типа, пишет строку `c.Поле = r.…("Поле", …)`.
   Если `ComponentReader` такого не умеет — метод туда (`PG.Core/ComponentReader.cs`), испорченное значение
   должно давать запасное, а не исключение.
2. **Описание для редактора** — `PG.EditorHost/Link/Describer.Field`: какой `kind` у поля и какое значение по
   умолчанию. `kind` — один из видов в `editor/pg_editor/widgets/fields.py` (`EDITORS`).
3. **Поле в «Свойствах»** — если подходящего вида нет, новый класс-редактор в `widgets/` и строка в `EDITORS`.

Проверка: тест в `PG.Game.Tests` на чтение и тест редактора, который добавляет компонент с таким полем.

## Методы, которые зовёт движок

| Метод в компоненте | Когда | Что можно в скобках |
|---|---|---|
| `Update` | каждый кадр | `ref` / `in` других компонентов объекта (до 5), `in Time`, `in GameInput`, `ObjectLink self` |
| `OnTriggerEnter/Stay/Exit`, `OnCollisionEnter/Stay/Exit` | касание (`PG.Physics`) | то же + `Contact contact` |
| `OnAnimationEvent` | событие в клипе | то же + `AnimationEvent` |
| `Awake`, `OnEnable`, `Start`, `OnDisable`, `OnDestroy` | объект появился, включился, исчезает; `Start` — и у компонента, добавленного посреди игры | компоненты, `ObjectLink self` |

`Update` превращается в класс-систему, которая проходит по всем объектам с нужными компонентами массивами
(ECS) и может делиться между ядрами. Поэтому параметр `ObjectLink self` не бесплатный: системе приходится
искать объект для каждого. Нужен — бери, не нужен — не пиши (замер в `LogicSpeedTests`).

Новый метод жизненного цикла добавляется строкой в `SystemModel.Calls` и веткой в `SystemModel.Write`; кто и
когда его зовёт — `PG.Game/Core/Life.cs` (`WorldLife`).

## Методы для событий и интерфейсы

- Любой открытый `void`-метод компонента с параметрами `ObjectLink self` и не больше чем одним значением
  (`float`, `int`, `bool`, `string`, `ObjectLink`) регистрируется как `code.AddCall("Door", "Open", …)`.
  Это то, что видно в «＋ Что вызвать» у события, и то, что зовёт `World.Call` в конце кадра.
  Методы `PgLater_…` (продолжения после Delay в «Логике») служебные: `Describer` их не показывает.
- Свои интерфейсы компонента (кроме пространств `PG`, `System`, `Friflo`) регистрируются как
  `code.AddInterface("IInteractable", "Door", e => e.HasComponent<Door>())` — на этом работают
  `ObjectLink.Implements` и `ObjectLink.Send`.

## Если генератор молчит или ругается

- **Компонента нет в списке** — struct не `public`, нет `IComponent` или забыто `partial`.
- **Ошибка `PG001`–`PG008` при сборке** — что значит каждая, написано в `Problems.cs`; место в коде сборка показывает сама.
- **Поменяла генератор, а сборка видит старое** — генераторы кэшируются сервером сборки:
  `dotnet build-server shutdown`, потом `engine/build.sh`.
