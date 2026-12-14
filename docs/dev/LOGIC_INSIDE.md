# «Логика» изнутри

> Незнакомое слово — в [Словаре](../start/WORDS.md). Впервые меняешь движок — сначала [Новое свойство за руку](../start/FIRST_PROPERTY.md).

Как граф Blueprint становится C# и как добавить узел. Как пользоваться — `LOGIC.md`.

## Путь графа

1. Граф — записи раздела `logic` документа: узлы `{type, x, y, values}` и провода `{type: "link", from: [узел, выход], to: [узел, вход]}`.
   На диске — `Logic/Имя.pglogic` (`core/logic/files.py`).
2. «Собрать» = сохранить. При сохранении `LogicActions._save` (`app/logic.py`) зовёт `logic_files.compile_to`:
   граф → `Scripts/Logic/Имя.cs`, интерфейсы → `Scripts/Logic/IИмя.cs`.
3. Потом обычная сборка скриптов (Ctrl+B): генератор делает из этого компонент, как из написанного руками.

## Сборщик — на C# (её решение 14.12)

Проект `engine/src/PG.LogicGraph`, без Stride: только текст. Редактор держит один процесс движка `PG.EditorHost --logic`
и шлёт ему граф строкой JSON (`editor/pg_editor/engine/logic_compiler.py`), обратно — код C# и что не так.

| Файл | Роль |
|---|---|
| `Graph.cs` | провода, отметки «узел сработал», точки остановки |
| `GraphValues.cs`, `GraphInputs.cs` | значения: выражение выхода, шаблон узла ($Порт, %Поле, @), вход по проводу с переводом типа |
| `GraphFlow.cs` | порядок действий: `Branch`, циклы, `Sequence`, ожидания |
| `GraphCalls.cs` | `Delay`/`Walk`, `Merge`, `Return`, `Call`, `CallOn`, `SendMessage` |
| `GraphWaits.cs` | цикл с ожиданием внутри — «по шагам» |
| `ComponentWriter.cs`, `ComponentMethods.cs`, `ComponentFile.cs` | компонент: поля-переменные, `Start`, `Update`, касания, свои методы, продолжения, файл |
| `Ports.cs`, `Project.cs` | кружки узлов; что сборщик знает о проекте (типы, интерфейсы, методы других графов) |
| `editor/pg_editor/core/logic/interfaces.py` | файлы `.pginterface` и C#-интерфейсы из них |

Переезд сверен: 129 графов (тесты редактора и её проект) дают тот же C# до символа, что прежний сборщик на Python —
`engine/tests/PG.LogicGraph.Tests` (образцы в `Corpus/`).

Метод берёт у движка только то, что встречается в его теле (`ComponentWriter.Params`): `self`, `transform`,
`time`, `input`. Это не украшение, а скорость — см. «Генератор», раздел про `Update`.

## Кружки, которые зависят от настроек

У `Method` и `Call` кружки не из JSON, а из параметров метода: `core/logic/ports.py`, функция `ports`. Её зовут все,
кто рисует, соединяет и собирает (окно графа, проверка проводов при загрузке, сборщик). Метод, обещанный
интерфейсом, берёт параметры у интерфейса (`logic_interfaces.known`). Провода к таким кружкам при загрузке не
выбрасываются, даже если кружка пока нет: он может появиться, когда прочитаются интерфейсы.

## Узел-конструкция на C#

Обычные узлы — методы на C# (`LOGIC.md`, «Свой узел для всех проектов»). Конструкции — то, что не метод: ветвление,
цикл, событие, переменная, ожидание. Каждая — поле `Construct` в своём файле
`engine/src/PG.LogicGraph/Constructs/<Раздел>/<Узел>.cs` (`logic_nodes.json` удалён 14.12), пример:

```cs
public static partial class Animation
{
    /// <summary>Аниматор: запустить переход.</summary>
    public static readonly Construct AnimSetTrigger = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Parameter"] = Field.Text("Jump"),
        },
        Code = "$Target.Get<Animator>().SetTrigger(\"%Parameter\");",
    };
}
```

Число с пределами — `Field.Float(1) with { Min = 0, Max = 3600 }`, выбор из списка редактора —
`Field.Choice("Speed") with { Source = "variables" }`, файл проекта — только ссылкой: `Field.Asset("Texture")` (не текстом). После сборки движка редактор видит узел сам.

| Ключ | Что |
|---|---|
| `In`, `Out` | порты и их типы: `flow` (белый провод — порядок), `float`, `bool`, `vector3`, `color`, `string`, `object`, `array`, `any` |
| `Code` | строка C# для узла-действия (у него есть `Do`); после неё — то, что подключено к `Then` |
| `Expr` | выражение C# для узла-значения |
| `Outs` | у узла с несколькими выходами-значениями — своё выражение на выход (`OnTriggerEnter`: `Other`, `Point`) |
| `Fields` | поля в «Свойствах» узла; поле с тем же именем, что вход, — значение, когда провода нет |
| `Event` | узел-начало: `start`, `update`, `button`, `contact`, `method` |

В шаблоне: `$Порт` — значение входа (провод или поле), `%Поле` — текст поля как есть, `@` — номер узла
(свой у каждого: для переменных цикла `item_@`). Вход-объект без провода — `self`. Объект в вход-место
(`vector3`) — сам подставляет `.Position`.

Подпись узла в поиске — ключ `node.Имя` в `locales/ru.json` и `en.json` (по-русски — чтобы искать «если»,
«ждать»). Тест: строка в `tests/test_logic_code.py`, что граф с узлом даёт нужный C#.

## Особый узел — код в Python

Если узел меняет форму кода (новый блок, новый метод, свой параметр), шаблона мало:

- **блок вокруг продолжения** (как циклы) — `LoopHeads` в `engine/src/PG.LogicGraph/GraphFlow.cs`: заголовок блока, тело из выхода `Body`, после — `Completed`;
- **своя ветка в `LogicGraph._step`** — `Branch`, `Delay`, `Call`, `SendMessage`;
- **новый вид события или метода** — `ComponentWriter` (`start`, `update`, `contacts`, `methods`).

Если для узла не хватает движка (`Delay` → `ObjectLink.CallLater`, `AddComponent` → `ObjectLink.Add`), сначала
метод в `PG.Game`, с комментарием `///` и тестом, потом узел, который его зовёт: тогда тем же можно
пользоваться и из C#.

## Подсветка сработавших узлов

`LogicGraph.hit` ставит перед каждым шагом `if (!PgTrace[k]) PgTrace[k] = true;`, массив регистрируется в
`LogicTrace.Register`. Движок раз в 0,15 с печатает `[Logic] граф|узлы`, редактор (`engine/console_lines.py` →
`LogicLink._traced` → `panels/graph/flash.py`) зажигает узлы. Номера узлов — номера в документе, а не в файле.

## Проверка

- `tests/test_logic_code.py` — граф → C# (сборщик на C#, без игры), за доли секунды; `engine/tests/PG.LogicGraph.Tests` —
  тот же C#, что раньше, на образцах.
- `tests/test_logic.py` — сборка и игра: касания, массивы, интерфейсы, Delay, сцены, подсветка.
- `engine/tests/PG.Game.Tests/LogicSpeedTests.cs` — сгенерированный код не медленнее написанного руками.
  Поменяла то, что генерирует `ComponentWriter`, — обнови образец `BenchLogicTurn` в этом тесте.
