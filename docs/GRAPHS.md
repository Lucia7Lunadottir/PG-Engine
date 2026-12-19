# Свой граф за 10 минут

Граф — это файл с узлами и проводами, который рисуют мышью во вкладке «Граф», а игра читает из кода.
Диалоги, квесты, сюжетные сцены, деревья навыков — всё это графы. Свой вид графа пишется одним классом C#
в папке `Scripts` проекта. Редактор узнаёт его сам после сборки скриптов.

Те же классы — в движке: `engine/src/PG.Game/Graphs` (карта — docs/map/PG.Game.md, раздел Graphs).

---

## 1. Класс графа

```csharp
[GraphKind("Диалог", File = "pgdialogue")]
public sealed class DialogueGraph : NodeGraph
{
    [Node("Начало")]
    public sealed class Start : GraphNode
    {
        [Output] public Flow Next;
    }

    [Node("Реплика", Category = "Слова", Tip = "Кто что говорит")]
    public sealed class Line : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;

        public ObjectLink Speaker;
        public string Text = "Привет";
    }
}
```

Что здесь что:

| Где | Что значит |
|---|---|
| `[GraphKind("Диалог")]` | имя вида в меню «Создать → Граф» |
| `File = "pgdialogue"` | расширение файлов этого вида. Без него — `pg` + имя класса маленькими буквами |
| класс внутри графа | вид узла. Узлы — только классы, вложенные в класс графа |
| `[Node("Реплика")]` | заголовок узла на поле. `Category` — группа в поиске узлов, `Tip` — подсказка там же, `Label` — поля, чьи значения видны в заголовке (`Label = [nameof(When)]`; без него — поле `Name`) |
| `[Input]`, `[Output]` | поле — кружок слева (вход) или справа (выход) |
| `Flow` | белый провод: «что дальше». Из выхода — один провод (`[Output(Many = true)]` — сколько угодно), во вход — сколько угодно, круги можно |
| остальные открытые поля | поля узла в «Свойствах», как у компонента |

Цвет кружка — по типу поля:

| Тип поля | Кружок |
|---|---|
| `Flow` | белый, порядок |
| `float`, `int` | число |
| `bool` | да/нет |
| `string` | текст |
| `Vector3` | точка |
| `Color` | цвет |
| `ObjectLink` | объект сцены |
| любой другой | «что угодно» |

---

## 2. Нарисовать граф

1. Сохрани скрипт — редактор соберёт его сам (или «Сборка → Собрать скрипты»).
2. В «Проекте»: правая кнопка → «Создать» → «Граф» → «Диалог».
3. Двойной щелчок по файлу — он откроется во вкладке «Граф».
4. Пробел или правая кнопка по полю — поиск узлов. Там только узлы этого вида.
5. Провод — тянуть от кружка к кружку. Поля узла — в «Свойствах».

---

## 3. Прочитать граф в игре

Поле компонента со ссылкой на файл графа — `GraphLink<T>`. В «Свойствах» в него кладут файл из «Проекта».

```csharp
public partial struct Talker : IComponent
{
    public GraphLink<DialogueGraph> Talk;

    void Start()
    {
        if (!Talk.Exists) return;

        var node = Talk.Value.First<DialogueGraph.Start>()?.Follow(nameof(DialogueGraph.Start.Next));

        while (node is DialogueGraph.Line line)
        {
            Console.WriteLine(line.Text);
            node = line.Follow(nameof(DialogueGraph.Line.Next));
        }
    }
}
```

Что есть у графа и узла:

| Что | Делает |
|---|---|
| `graph.First<T>()` | первый узел вида `T` (самый левый на поле) или `null` |
| `graph.All<T>()` | все узлы вида `T`, слева направо |
| `graph.Find(id)` | узел по его id в файле |
| `node.Follow("Next")` | узел на другом конце провода из выхода `Next`; `null` — провода нет |
| `node.FollowAll("Next")` | все узлы на проводах из этого выхода |
| `graph.Source(node, "In")` | откуда пришёл провод во вход |
| `graph.Wires` | все провода: `From`, `Output`, `To`, `Input` |

Имя выхода лучше писать через `nameof(…)`: переименуешь поле — компилятор подскажет все места.

Граф читается из файла один раз и хранится в мире (`World.Current.Graphs`). Узел, которого уже нет в коде
(класс удалили или переименовали), при чтении пропускается; в редакторе он остаётся на поле с прежними проводами —
его можно удалить или вернуть класс.

---

## 4. Файл

```json
{"format": 1, "kind": "DialogueGraph", "nodes": {
  "n1": {"type": "Start", "x": 0, "y": 0, "values": {}},
  "n2": {"type": "Line", "x": 300, "y": 0, "values": {"Text": "Привет"}},
  "l1": {"type": "link", "from": ["n1", "Next"], "to": ["n2", "In"]}
}}
```

В редакторе узлы хранятся как «Вид.Узел» (`DialogueGraph.Line`), чтобы узлы всех видов жили в одном разделе
документа. В файл пишется короткое имя и `kind`. Чтение и запись — `editor/pg_editor/core/assets/kind_graph_files.py`,
список видов — `editor/pg_editor/core/graph_kinds.py`.

---

## 5. Встроенные виды

Готовый встроенный вид — «Поведение» для ИИ (docs/AI.md): `engine/src/PG.Game/Behaviours/BehaviourGraph.cs` — пример побольше.


Виды из самого движка (`engine/src/PG.Game`, класс с `[GraphKind]`) попадают в редактор через
`engine/build.sh` → `editor/pg_editor/data/generated/graph_kinds.json`. Виды проекта — через описание компонентов
после сборки скриптов (ключи `graph:Имя`).

Проверка всего пути — `editor/tests/test_own_graphs.py`: скрипт → меню → провода мышью → файл → игра.
