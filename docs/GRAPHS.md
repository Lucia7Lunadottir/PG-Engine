# Свой граф за 10 минут

Граф — это файл с узлами и проводами, который рисуют мышью во вкладке «Граф», а игра читает из кода.
Диалоги, квесты, сюжетные сцены, деревья навыков — всё это графы. Свой вид графа пишется одним классом C#
в папке `Scripts` проекта. Редактор узнаёт его сам после сборки скриптов.

Те же классы — в движке: `engine/src/PG.Game/Graphs` (карта — docs/map/PG.Game.md, раздел Graphs).
Готовые виды на них же: «Поведение» (docs/AI.md) и «Диалог» (docs/DIALOGUES.md). Пример ниже — своя «Записка»:
у своего вида имя класса и `GraphKind` не должны совпадать со встроенными.

---

## 1. Класс графа

```csharp
[GraphKind("Записка", File = "pgnote")]
public sealed class NoteGraph : NodeGraph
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
| `[GraphKind("Записка")]` | имя вида в меню «Создать → Граф» |
| `File = "pgnote"` | расширение файлов этого вида. Без него — `pg` + имя класса маленькими буквами |
| `Loops = false` | провода не замыкаются в круг (у Shader Graph, VFX Graph и «Логики»: они считают значения по проводам). Без него круги можно — диалог возвращается к прежней реплике |
| класс внутри графа | вид узла. Узлы — только классы, вложенные в класс графа |
| `[Node("Реплика")]` | заголовок узла на поле. `Category` — группа в поиске узлов, `Tip` — подсказка там же, `Label` — поля, чьи значения видны в заголовке (`Label = [nameof(When)]`; без него — поле `Name`) |
| `[Input]`, `[Output]` | поле — кружок слева (вход) или справа (выход) |
| `Flow` | белый провод: «что дальше». Из выхода — один провод (`[Output(Many = true)]` — сколько угодно), во вход — сколько угодно. Провод-значение — наоборот: во вход один, из выхода сколько угодно. Правило одно для всех графов, и «Логики» тоже |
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
| `AnyValue`, `ShaderVector3`… | провода без своего типа C# (`engine/src/PG.Game/Graphs/GraphPorts.cs`) |
| любой другой | «что угодно» |

Ещё три вещи — так устроены узлы Shader Graph, и твои могут так же:

```csharp
[Input<float>] public float Scale = 1;        // вход-число; пока провода нет — число вписывают в узел
[Input<AnyValue>] public float X;             // провод любого типа, а в узле — число
[Input, Output] public ParticleStream Flow;   // сквозной кружок: слева пришло, справа ушло дальше
[Output<float>] public float Value;           // узел-число: вписала — оно и выходит
```

| Где | Что значит |
|---|---|
| `[Input<T>]`, `[Output<T>]` | кружок с проводом типа `T` **и** поле в «Свойствах» узла. Просто `[Input]` — только кружок |
| `[Node(Name = "Min")]` | имя узла в файле, если имя класса занято: в C# поле не может называться как свой класс (узел `Color` с полем `Color`), а класс `Min` внутри графа закрыл бы атрибут `[Min]` |
| `[Node(Look = "frame")]` | рамка-комментарий; `"reroute"` — точка-перегиб на проводе |
| `[GraphKind(…, Window = "shader")]` | файлы открываются не в общей вкладке «Граф», а в своей (у Shader Graph там просмотр материала) |

Поля узлов описывает тот же код, что поля компонентов (`engine/src/PG.EditorHost/Link/FieldDescriber.cs`):
`[Min]`, `[Max]`, `[Range]`, `[ShowIf]`, `[Choice]`, `[Kind]`, `[Tooltip]`, `[Default]` работают одинаково везде.

**Поля у провода.** Провод тоже может нести данные — как переход в «Аниматоре» несёт условия и время. Вложенный класс
графа, наследник `WireFields` (у вида — не больше одного):

```csharp
[Node("Настрой")]                               // заголовок в «Свойствах» провода
public sealed class Mood : WireFields
{
    public float Weight = 1;
}
```

Новый провод получает значения по умолчанию, щелчок по проводу показывает его поля в «Свойствах», в файле они лежат
в `"values"` у записи провода. В игре: `wire.As<NoteGraph.Mood>().Weight`.

**Группы — вложенные графы.** Узел с `Look = "group"` — группа, внутри которой свой граф (как подграф состояний):

```csharp
[Node("Группа", Look = "group", Label = [nameof(Name)])]
public sealed class Group : GraphNode
{
    public string Name = "";
}
```

| Где | Что |
|---|---|
| G на выделенных узлах | собрать их в группу: группа встаёт на их место |
| двойной щелчок по группе | открыть её; путь сверху «⌂ › Бой › Атака» — назад |
| кружки группы | свободные концы узлов внутри: «Реплика 2 · Next»; провод к ним идёт к узлу внутри |
| Delete на группе | удаляет и всё внутри (Ctrl+Z вернёт) |
| в файле | у узла внутри — `"group": "<id группы>"` |
| в игре | `node.InGroup` — группа узла (null — верх), `graph.Inside(group)` — узлы прямо внутри |

**Поля графа и слои.** Открытые поля самого класса вида — «Свойства» графа (щелчок по имени файла над полем), в файле —
`"values"` наверху, в игре — поля объекта графа. Вложенный наследник `GraphLayer` включает слои — несколько графов
в одном файле, как слои «Аниматора»:

```csharp
[GraphKind("Движения", File = "pgmoves")]
public sealed class MovesGraph : NodeGraph
{
    public float Speed = 2;                    // поле графа

    public sealed class Layer : GraphLayer     // слои; поля — «Свойства» слоя
    {
        public float Weight = 1;
    }
}
```

Над полем — вкладки слоёв и «＋»; щелчок по вкладке открывает слой и показывает его имя и поля в «Свойствах». Первый
слой «Base Layer» появляется сам, последний не удаляется. В файле — `"layers": [{"id", "name", "values"}]`, у узла —
`"layer"`. В игре: `graph.Layers`, `layer.Name`, `layer.Nodes`, `layer.As<MovesGraph.Layer>().Weight`, `node.Layer`.
Код — `editor/pg_editor/core/graph_settings.py` (в документе это записи `@graph` и `@layer` того же раздела — правки
идут с Ctrl+Z), `engine/src/PG.Editor/Graphs/GraphLayerTabs.cs` (вкладки).

Провода в игре идут между настоящими узлами: `Follow` через границу группы ведёт к узлу внутри. Группы есть у
«Диалога» и «Поведения»; свой вид получает их, объявив такой узел. Код — `editor/pg_editor/core/graph_groups.py`
(уровни), `editor/pg_editor/app/graph_shown.py` (кружки группы), `engine/src/PG.Editor/Graphs/GraphPath.cs` (путь).

---

## 2. Нарисовать граф

1. Сохрани скрипт — редактор соберёт его сам (или «Сборка → Собрать скрипты»).
2. В «Проекте»: правая кнопка → «Создать» → «Граф» → «Записка».
3. Двойной щелчок по файлу — он откроется во вкладке «Граф».
4. Пробел или правая кнопка по полю — поиск узлов. Там только узлы этого вида.
5. Провод — тянуть от кружка к кружку. Поля узла — в «Свойствах».

---

## 3. Прочитать граф в игре

Поле компонента со ссылкой на файл графа — `GraphLink<T>`. В «Свойствах» в него кладут файл из «Проекта».

```csharp
public partial struct Reader : IComponent
{
    public GraphLink<NoteGraph> Note;

    void Start()
    {
        if (!Note.Exists) return;

        var node = Note.Value.First<NoteGraph.Start>()?.Follow(nameof(NoteGraph.Start.Next));

        while (node is NoteGraph.Line line)
        {
            Console.WriteLine(line.Text);
            node = line.Follow(nameof(NoteGraph.Line.Next));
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
| `graph.Wires` | все провода: `From`, `Output`, `To`, `Input`; поля провода — `wire.As<T>()` (`WireFields`) |

Имя выхода лучше писать через `nameof(…)`: переименуешь поле — компилятор подскажет все места.

Файл читает `engine/src/PG.Core/Graphs/GraphFile.cs` — то же чтение, что у Shader Graph и VFX Graph: рамки и перегибы
проводов только для глаз, провод через перегиб — провод от источника. Граф читается из файла один раз и хранится в мире (`World.Current.Graphs`). Узел, которого уже нет в коде
(класс удалили или переименовали), при чтении пропускается; в редакторе он остаётся на поле с прежними проводами —
его можно удалить или вернуть класс.

---

## 4. Файл

```json
{"format": 1, "kind": "NoteGraph", "nodes": {
  "n1": {"type": "Start", "x": 0, "y": 0, "values": {}},
  "n2": {"type": "Line", "x": 300, "y": 0, "values": {"Text": "Привет"}},
  "l1": {"type": "link", "from": ["n1", "Next"], "to": ["n2", "In"], "values": {"Weight": 1}}
}}
```

В редакторе узлы хранятся как «Вид.Узел» (`NoteGraph.Line`), чтобы узлы всех видов жили в одном разделе
документа. В файл пишется короткое имя и `kind`. Чтение и запись — `editor/pg_editor/core/assets/kind_graph_files.py`,
список видов — `editor/pg_editor/core/graph_kinds.py`.

---

## 5. Встроенные виды

Встроенные виды на этом же API:

- «Поведение» для ИИ (docs/AI.md): `engine/src/PG.Game/Behaviours/BehaviourGraph.cs`;
- «Диалог» (docs/DIALOGUES.md): `engine/src/PG.Game/Dialogues/DialogueGraph.cs`;
- Shader Graph (docs/SHADERS.md): `engine/src/PG.Game/Graphs/Shader/` — 52 узла, по файлу на узел;
- VFX Graph (docs/VFX.md): `engine/src/PG.Game/Graphs/Vfx/` — 63 узла;
- «Логика» (docs/LOGIC.md): `engine/src/PG.Game/Graphs/Logic/` — 94 конструкции; что узел пишет в C# — `[LogicCode]`,
  `[LogicExpression]`… (свои данные узла для вкладки — наследник `NodeDataAttribute`, кружка — `PortDataAttribute`).

- «Аниматор» (docs/ANIMATION.md): `engine/src/PG.Game/Graphs/Animator/AnimatorGraph.cs` — параметры (поля графа), слои
  (`GraphLayer`: вес, маска), группы (Sub-State Machine), переход — провод с полями (`WireFields`: условия, время).
  Игра читает и старый `.pgcontroller`, и новый (`PG.Core/Animation/GraphControllerReader.cs`) в один и тот же
  контроллер; старый в новый переводит `editor/pg_editor/core/anim/controller_graph.py`. В редакторе — своя вкладка
  с полем-машиной состояний, но данные и правки общие: раздел `animator`, команды `graph_*` (docs/EDITOR_CSHARP.md).


Виды из самого движка (`engine/src/PG.Game`, класс с `[GraphKind]`) попадают в редактор через
`engine/build.sh` → `editor/pg_editor/data/generated/graph_kinds.json`. Виды проекта — через описание компонентов
после сборки скриптов (ключи `graph:Имя`).

Проверка всего пути — `editor/tests/test_own_graphs.py`: скрипт → меню → провода мышью → файл → игра.
