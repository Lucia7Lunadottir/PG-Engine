# «Логика» изнутри

> Незнакомое слово — в [Словаре](../start/WORDS.md). Впервые меняешь движок — сначала [Новое свойство за руку](../start/FIRST_PROPERTY.md).

Как граф Blueprint становится C# и как добавить узел. Как пользоваться — `LOGIC.md`.

## Путь графа

1. Граф — записи раздела `logic` документа: узлы `{type, x, y, values}` и провода `{type: "link", from: [узел, выход], to: [узел, вход]}`.
   На диске — `Logic/Имя.pglogic` (`core/logic_files.py`).
2. «Собрать» = сохранить. При сохранении `LogicActions._save` (`app/logic.py`) зовёт `logic_files.compile_to`:
   граф → `Scripts/Logic/Имя.cs`, интерфейсы → `Scripts/Logic/IИмя.cs`.
3. Потом обычная сборка скриптов (Ctrl+B): генератор делает из этого компонент, как из написанного руками.

## Сборщик: три файла

| Файл | Роль |
|---|---|
| `core/logic_code.py` — `LogicGraph` | провода, значения (`expr`, `input`), порядок действий (`chain`, `step`), особые узлы: `Branch`, циклы, `Delay`, `Call`, `SendMessage` |
| `core/logic_component.py` — `ComponentWriter` | из чего состоит компонент: поля-переменные, `Start`, `Update`, касания, свои методы, продолжения после `Delay`, отметки для подсветки |
| `core/logic_interfaces.py` | файлы `.pginterface` и C#-интерфейсы из них |

Метод берёт у движка только то, что встречается в его теле (`ComponentWriter._params`): `self`, `transform`,
`time`, `input`. Это не украшение, а скорость — см. «Генератор», раздел про `Update`.

## Новый узел — запись в JSON

`data/logic_nodes.json`, пример:

```json
"AnimSetTrigger": {
  "category": "Animation",
  "in": {"Do": "flow", "Target": "object"},
  "out": {"Then": "flow"},
  "code": "$Target.Get<Animator>().SetTrigger(\"%Parameter\");",
  "fields": {"Parameter": {"kind": "str", "default": "Jump"}}
}
```

| Ключ | Что |
|---|---|
| `in`, `out` | порты и их типы: `flow` (белый провод — порядок), `float`, `bool`, `vector3`, `color`, `string`, `object`, `array`, `any` |
| `code` | строка C# для узла-действия (у него есть `Do`); после неё — то, что подключено к `Then` |
| `expr` | выражение C# для узла-значения |
| `outs` | у узла с несколькими выходами-значениями — своё выражение на выход (`OnTriggerEnter`: `Other`, `Point`) |
| `fields` | поля в «Свойствах» узла; поле с тем же именем, что вход, — значение, когда провода нет |
| `event` | узел-начало: `start`, `update`, `button`, `contact`, `method` |

В шаблоне: `$Порт` — значение входа (провод или поле), `%Поле` — текст поля как есть, `@` — номер узла
(свой у каждого: для переменных цикла `item_@`). Вход-объект без провода — `self`. Объект в вход-место
(`vector3`) — сам подставляет `.Position`.

Подпись узла в поиске — ключ `node.Имя` в `locales/ru.json` и `en.json` (по-русски — чтобы искать «если»,
«ждать»). Тест: строка в `tests/test_logic_code.py`, что граф с узлом даёт нужный C#.

## Особый узел — код в Python

Если узел меняет форму кода (новый блок, новый метод, свой параметр), шаблона мало:

- **блок вокруг продолжения** (как циклы) — `LOOPS` в `logic_code.py`: заголовок блока, тело из выхода `Body`, после — `Completed`;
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

- `tests/test_logic_code.py` — граф → C#, без движка, за доли секунды.
- `tests/test_logic.py` — сборка и игра: касания, массивы, интерфейсы, Delay, сцены, подсветка.
- `engine/tests/PG.Game.Tests/LogicSpeedTests.cs` — сгенерированный код не медленнее написанного руками.
  Поменяла то, что генерирует `ComponentWriter`, — обнови образец `BenchLogicTurn` в этом тесте.
