# Редактор на C#

Решение 14.12.2026: редактор переезжает на C# целиком. Этот документ — для того, кто развивает сам редактор
(не расширения проекта — про них `EXTENSIONS.md`). Здесь: как устроено окно редактора на C#, как написать своё,
что уже перенесено и что осталось. Документ растёт вместе с переездом: новая панель на C# — новый раздел здесь.

## Коротко: что где сейчас

| Часть | Язык | Где лежит |
|---|---|---|
| Движок, игра | C# | `engine/src` |
| Описания компонентов, узлов, настроек | C# | struct с атрибутами в `engine/src/PG.Game`, узлы — `engine/src/PG.LogicGraph` |
| Сборщик графов «Логики» | C# | `engine/src/PG.LogicGraph` |
| Содержимое «Свойств» | C# | `engine/src/PG.Editor/Inspector` |
| Окно Timeline целиком | C# | `engine/src/PG.Editor/Timeline` |
| Окно «Иерархия» целиком | C# | `engine/src/PG.Editor/Hierarchy` |
| Окно «Консоль» целиком | C# | `engine/src/PG.Editor/Console` |
| Элементы интерфейса (кнопки, поля, раскладка, события) | C# | `engine/src/PG.Ui` |
| Главное окно, панели, сцена, документ, отмена | **Python** | `editor/pg_editor` (около 37 тысяч строк) |
| Прослойка, которая показывает C#-окна внутри Python-редактора | **Python** | `editor/pg_editor/panels/extensions` |

Правило: **новый код панелей — только на C#.** Python трогаем, только чтобы починить то, что ещё не перенесено.

## Как устроено окно на C#

Окно — класс, наследник `EditorWindow`. Он один раз строит дерево элементов (`CreateGUI`), дальше живёт событиями,
как окно на UI Toolkit.

```
ваш класс окна (C#)
    │  строит дерево: VisualElement, Button, TextField…
    ▼
PG.Ui: раскладка и стили → список «что нарисовать» (прямоугольник, картинка, текст)
    │
    ▼
хозяин окна показывает картинку и отдаёт мышь и клавиши
```

Хозяин сегодня — Python-редактор на Qt. У него два способа показать окно:

| Способ | Как выглядит | Кто так показан |
|---|---|---|
| **Картинкой** | Хозяин рисует готовый список «что нарисовать». Окно выглядит так, как его разложил PG UI | окна расширений проекта; так будет показана лента Timeline |
| **Виджетами** | Хозяин получает дерево элементов и строит из него настоящие виджеты Qt | «Свойства» |

Честно о границе: в обоих способах на экран рисует пока Qt. Сам C#-код окна от этого не зависит — он строит дерево
элементов и слушает события. Когда появится свой хозяин на C# (окно движка вместо Qt), окна не придётся переписывать.
Свой хозяин — последний и самый большой шаг переезда.

Виджетами показаны «Свойства», потому что там нужны готовые сложные поля (выбор файла с поиском, цвет, кривые).
У этого способа есть цена: каждому новому виду элемента нужен свой виджет в прослойке
(`panels/extensions/widget_kinds.py`, `widget_refs.py`). Поломки вида «в новых „Свойствах“ не видно картинки» и
«поля правила встали в строку» были именно там. Поэтому новые окна делаем картинкой.

## Своё окно: самое короткое

```csharp
using PG.UIElements;

namespace PG.Editor.Example;

/// <summary>Окно «Счётчик»: кнопка и число.</summary>
public sealed class CounterWindow : EditorWindow
{
    private int count;

    public override void CreateGUI()
    {
        var number = new Label("0");
        var more = new Button(() =>
        {
            count++;
            number.text = count.ToString();
        }) { text = "Ещё" };

        rootVisualElement.Add(number);
        rootVisualElement.Add(more);
    }
}
```

Чтобы редактор открывал окно сам (как «Свойства»), его имя добавляют в `ExtensionHost.builtins`
(`engine/src/PG.Editor/ExtensionHost.cs`), а хозяин открывает его сообщением `open`
(`editor/pg_editor/app/extension_windows.py`, `BUILTINS`).

## Что окно получает от редактора

| Когда | Метод окна |
|---|---|
| Окно открыли | `CreateGUI()` — построить дерево элементов |
| Выделили другое | `OnSelectionChange()` |
| Сцена поменялась | `OnHierarchyChange()` |
| Окно закрыли | `OnDestroy()` |

## События элементов

Те же, что в игре (`docs/UI.md`). Для окон редактора важнее всего:

| Событие | Когда | Пример |
|---|---|---|
| `ClickEvent` | нажали и отпустили | `button.clicked += Save;` |
| `PointerDownEvent`, `PointerMoveEvent`, `PointerUpEvent` | тянут мышью; элемент получает движения и за своим краем | перетаскивание клипа |
| `ContextClickEvent` | правая кнопка | меню клипа |
| `WheelEvent` | колесо; кто слушает — тот забирает его у прокрутки | масштаб ленты: `if (e.ctrlKey) Zoom(e.delta);` |
| `KeyDownEvent` | клавиша, пока мышь над элементом и в поле не печатают | `Delete` — удалить клип, `s` — разрезать |
| `ChangeEvent<T>` | поле поменяло значение | `field.RegisterValueChangedCallback(e => Write(e.newValue));` |
| `FocusOutEvent` | из поля ввода ушли: Enter, Escape (`cancelled`) или щелчок мимо | принять новое имя |

У событий мыши, колеса и клавиш есть `ctrlKey`, `shiftKey`, `altKey`.

## Разговор с редактором

Окно на C# не трогает сцену напрямую: оно просит редактор. Так правки идут через документ и отменяются Ctrl+Z.

```csharp
// спросить
var answer = ExtensionHost.Current.Bridge.Call("section_get", new() { ["section"] = "materials", ["id"] = "Red.pgmat" });

// поменять (одна отмена)
ExtensionHost.Current.Bridge.Call("set_material", new() { ["key"] = "Red.pgmat", ["path"] = new[] { "Roughness" }, ["value"] = 0.2 });
```

Команды — методы с `@command` и `@edit` в `editor/pg_editor/app/remote_*.py`. Те же команды у пульта `pgctl`
(`./pgctl help` покажет все). Пока документ сцены живёт в Python, новые команды дописываются там.

## Окно Timeline на C#

Перенесено целиком (14.12.2026). Python-окна Timeline больше нет: удалены `panels/timeline`, `widgets/timeline_view.py`,
`timeline_paint.py`, `core/anim/timeline_model.py`, `timeline_ops.py`.

На Python остались два маленьких куска — оба из-за того, что окно сцены ещё на Python:

| Файл | Зачем |
|---|---|
| `editor/pg_editor/app/timeline.py` | какой файл открыт (из «Проекта» или Timeline выделенного Director), показ момента в сцене, ручки |
| `editor/pg_editor/core/anim/tween_clip.py` | ручки конца Tween в «Сцене» читают и пишут клип в файле |

### Из чего состоит

| Класс | Что делает | Файл |
|---|---|---|
| `TimelineDocument` | открытый `.pgtimeline`: дорожки, длина, чтение и запись, отмена | `PG.Editor/Timeline/TimelineDocument.cs` |
| `TimelineEdits` | все правки: добавить, удалить, сдвинуть, дублировать, разрезать, Override-дорожка, порядок | `TimelineEdits.cs` |
| `ClipDefaults` | с какими полями появляется новый клип каждого вида | `ClipDefaults.cs` |
| `TimelineBlends` | переходы клипов для рисования — теми же формулами, что в игре | `TimelineBlends.cs` |
| `StripLayout` | где что лежит на ленте: секунда ↔ точка экрана, место клипа, кнопок шапки; что под мышью; прилипание | `StripLayout.cs` |
| `StripShapes` | «кирпичики» рисования: плашка, линия, ромб, надпись — обычные элементы, поставленные точно по месту | `StripShapes.cs` |
| `StripPainter` | как лента выглядит: линейка, шапки, клипы, клинья переходов, бегунок | `StripPainter.cs` |
| `TimelineStrip` | элемент ленты: слушает мышь, колесо и клавиши и говорит событиями, что сделали | `TimelineStrip.cs` |
| `TimelineWindow` | окно: полоска с кнопками, лента, действия (каждое — один шаг отмены) | `TimelineWindow.cs` |
| `TimelineMenus` | какие пункты меню когда показать | `TimelineMenus.cs` |
| `PopupMenu` | меню по правой кнопке — для любого окна редактора на C# | `PG.Editor/PopupMenu.cs` |
| `ClipFields` | какие поля у клипа, ключа, сигнала и дорожки каждого вида | `ClipFields.cs` |
| `ClipForm` | «Свойства» выбранного — справа от ленты; поля строят те же строители, что в «Свойствах» объекта | `ClipForm.cs` |

### Как лента рисуется

В PG UI нет отдельного «рисования линий», и оно не понадобилось. Всё на ленте — обычные элементы:

- **плашка** (клип, шапка дорожки) — элемент с `position: absolute` и точными `left`, `top`, `width`, `height`;
- **линия** (кривая перехода, перечёркнутый глаз) — тонкая плашка, повёрнутая стилем `transform: rotate(…)`;
- **ромб** (ключ) — квадрат, повёрнутый на 45°.

Цвета темы — классы `tl-…` в `PG.Editor/EditorStyle.cs` (переменные `--text`, `--dim`, `--field`…), поэтому лента
меняется вместе с темой редактора. Мышь эти элементы не ловят (`pointer-events: none`): её слушает сама лента и по
`StripLayout` решает, во что попали. Так перетаскивание не теряет клип, когда лента перерисовывается.

Лента ничего не записывает сама. Она сообщает окну событиями (`Placed`, `AddWanted`, `MenuWanted`…), а окно зовёт
`TimelineEdits`, пишет файл и просит ленту перерисоваться.

### Как добавить поле клипу

Поле описывается одной строкой в `ClipFields.Of` — так же, как поле компонента:

```csharp
"Audio" =>
[
    .. Times,
    F("sound", "sound", "", Options(Sounds)),
    F("volume", "float", 1.0, Range(0, 4)),
    F("pitch", "float", 1.0, Range(.1, 4)),        // новое поле
    …
],
```

Виды полей (`float`, `bool`, `enum`, `vec3`, `entity`, `file`, `clip`, `sound`…) — те же, что в «Свойствах» объекта:
форму строит `FieldMakers`. Значение по умолчанию для нового клипа — в `ClipDefaults.New`. Чтобы игра его слышала,
поле читают в `engine/src/PG.Core/Timeline/TrackReader.cs`.

### Проигрывание и такты окна

Окно, которое само что-то играет, просит у хозяина такты и двигает своё время в `Update`:

```csharp
public void TogglePlay()
{
    playing = !playing;
    since.Restart();
    KeepUpdating(playing);          // такты без остановки, пока играет
}

public override void Update()       // около тридцати раз в секунду
{
    if (!playing) return;
    ShowTime(strip.Time + since.Elapsed.TotalSeconds);
    since.Restart();
}
```

### Своя отмена

У Timeline отмена своя (файл живёт отдельно от сцены), поэтому Ctrl+Z, Ctrl+Shift+Z, Ctrl+D и пробел, пока мышь над
окном, идут ему, а не меню редактора. Хозяин отдаёт их окну, у которого стоит `own_keys`
(`editor/pg_editor/app/extension_windows.py`). Окно получает их обычным `KeyDownEvent` с `ctrlKey` и `shiftKey`.

Файл могут поправить и не из окна — ручками конца Tween в «Сцене». Окно замечает это (`TakeOutsideEdits`),
показывает новое, а прежнее оставляет шагом отмены: `TimelineDocument.Reload`.

### Как добавить пункт меню клипа

```csharp
// TimelineMenus.For, рядом с остальными пунктами клипа
menu.Add("Подогнать длину под анимацию", () => window.FitLength(track, item), !locked);

// TimelineWindow: действие — один шаг отмены
public void FitLength(int track, int item)
{
    doc.Remember();
    TimelineDocument.Spots(doc.Track(track))[item]!["length"] = 2.5;
    Done((track, item));        // записать файл, перерисовать, показать момент в сцене
}
```

### Как добавить кнопку в шапку дорожки

1. Имя кнопки — в `StripLayout.Buttons` (её место посчитается само: `StripLayout.ButtonBox`).
2. Как она выглядит — в `StripPainter.Header` (образец — `Eye` и `Lock`).
3. Что делает — в `TimelineStrip.HeaderButton`: поднять событие; окно подпишется на него в `CreateGUI`.

### Меню для своего окна

```csharp
element.RegisterCallback<ContextClickEvent>(e =>
{
    var menu = new PopupMenu();
    menu.Add("Дублировать", Duplicate);
    menu.Add("Разрезать", Split, enabled: CanSplit());
    menu.AddSeparator();
    menu.Add("Удалить", Remove);
    menu.Show(rootVisualElement, e.position);
});
```

Отмена у Timeline своя, не через сцену: файл живёт отдельно. Правило одно — перед правкой `doc.Remember()`,
это и есть один шаг Ctrl+Z. Все методы `TimelineEdits` делают это сами:

```csharp
var doc = TimelineDocument.Read(path);
int track = TimelineEdits.AddTrack(doc, "Animation", heroId);
int clip = TimelineEdits.AddItem(doc, track, time: 1.5);
TimelineEdits.SetItem(doc, track, clip, "clip", "Hero.glb#Walk");
TimelineEdits.SplitItem(doc, track, clip, time: 2.2);       // разрезать по бегунку
doc.Undo();                                                  // разрез отменён
doc.Write(path);
```

Пока клип тянут мышью, шаг отмены запоминают один раз в начале, а `TimelineEdits.Place` зовут на каждом движении:
так всё перетаскивание — одна отмена.

### Как добавить новый вид дорожки

1. **Движок.** Запись дорожки и клипа в `engine/src/PG.Core/Timeline/TimelineFile.cs`, чтение — `TrackReader.cs`,
   проигрыватель — класс-наследник `TrackPlayer<T>` в `engine/src/PG.EditorHost/Timeline/`, добавить его в список
   в `PlayGame.cs`. Образец — `SubTimelineTrackPlayer.cs` (вложенные Timeline).
2. **Окно.** Имя вида — в `TimelineDocument.Kinds`, поля нового клипа — в `ClipDefaults.New`.
3. **Документация.** Строка в таблице дорожек в `docs/TIMELINE.md`.
4. **Тесты.** В игре — `editor/tests/test_timeline.py`, окно — `engine/tests/PG.Editor.Tests/TimelineDocumentTests.cs`.

## Окно «Иерархия» на C#

Перенесено целиком (15.12.2026). Python-панели больше нет: удалена `panels/hierarchy`.

| Класс | Что делает | Файл |
|---|---|---|
| `HierarchyRow` | одна строка: объект сцены или кость в ветке «Скелет» | `HierarchyTree.cs` |
| `HierarchyTree` | дерево как данные: кто в ком лежит, что свёрнуто, поиск, диапазон для Shift, «не бросить в себя» | `HierarchyTree.cs` |
| `HierarchyRowView` | как строка выглядит: отступ, стрелка, значок, имя; поле переименования | `HierarchyRowView.cs` |
| `HierarchyList` | список: щелчки, Ctrl и Shift, стрелка папки, перетаскивание, клавиши, переименование | `HierarchyList.cs` |
| `HierarchyWindow` | окно: поиск, «Новая папка», меню; всё, что сделал человек, уходит редактору командами | `HierarchyWindow.cs` |

### Откуда окно берёт сцену

Одной командой `hierarchy`: редактор отдаёт строки в порядке сцены (номер, имя, родитель, работает ли, папка ли,
копия ли префаба, значок), выделение, скелет выделенной модели и объект, на который указали. Окно спрашивает её,
когда выделили другое (`OnSelectionChange`) и когда сцена поменялась (`OnHierarchyChange`); строки перестраиваются,
только если поменялось то, что в них видно, — перетаскивание объекта в сцене дерево не трогает.

### Что окно просит у редактора

| Что сделал человек | Команда |
|---|---|
| выделил строки, щёлкнул по кости | `hierarchy_select` |
| дважды щёлкнул | `hierarchy_focus` |
| переименовал | `hierarchy_rename` |
| перетащил внутрь, выше, ниже | `hierarchy_drop` |
| унёс строку за край окна | `hierarchy_drag` — дальше её несёт редактор: в поле «Свойств», в «Проект» |
| открыл меню | `hierarchy_menu` — что предложить; `create`, `hierarchy_run`, `hierarchy_prefab` — что сделать |

Команды лежат в `editor/pg_editor/app/remote_hierarchy.py`, связка с редактором — `app/hierarchy.py` (`HierarchyLink`):
они на Python, пока документ сцены и окно сцены на Python.

### Список и дерево — отдельно

`HierarchyTree` ничего не рисует и сцену не трогает, поэтому проверяется без окна:

```csharp
var tree = new HierarchyTree();
tree.Show(rows);
tree.Filter = "ёлка";               // остались подходящие и их родители
tree.Toggle("World");               // свернуть папку
List<ShownRow> visible = tree.Shown();
```

`HierarchyList` рисует `tree.Shown()` строками по 24 точки и слушает мышь на себе, а не на строках: строки
перестраиваются при каждом выделении, и перетаскивание иначе теряло бы «схваченную» строку. Что под мышью, список
считает сам: номер строки = (y мыши − верх списка + прокрутка) / высота строки.

### Переименование в строке

Вместо имени ставится поле ввода, в которое можно печатать сразу (`field.Focus()`), а итог приходит событием
`FocusOutEvent`: `cancelled` — нажали Escape, иначе Enter или щелчок мимо.

```csharp
var field = new TextField { value = name };
field.RegisterCallback<FocusOutEvent>(e => { if (!e.cancelled) Rename(field.value); });
row.Add(field);
field.Focus();
```

Пока в окне печатают, обычные клавиши идут ему, а не редактору: иначе W, E, R в поиске переключали бы инструменты
сцены, а Delete удалял бы объект. Окно само сообщает хозяину, что в нём печатают
(`editor/pg_editor/panels/extensions/view_keys.py`).

### Как добавить колонку или значок в строку

Строку собирает `HierarchyRowView.Build`. Новое, что строка должна знать об объекте, добавляют в трёх местах:
поле в `HierarchyRow`, чтение в `HierarchyTree.Read` и значение в `HierarchyLink.rows` (`app/hierarchy.py`).

### Как добавить пункт меню

Команды редактора (дублировать, удалить, папка…) берутся из `editor/pg_editor/commands.py` — новый пункт там появится
в меню сам. Свой пункт окна — в `HierarchyWindow.ShowMenu`: `built.Add("Название", () => …)`.

### Мышь попадает только в «плотное»

Элемент без фона, картинки и текста щелчков не ловит: сквозь него «видно» то, что под ним. Поэтому у списка есть фон
(`.hr-list { background: … }`), иначе щелчок по пустому месту под строками до списка не дошёл бы.

## Окно «Консоль» на C#

Перенесено целиком (15.12.2026). Python-панели больше нет: удалена `panels/console`.

Окно одно — `ConsoleWindow` (`engine/src/PG.Editor/Console/ConsoleWindow.cs`): полоска с «Очистить», «Сложить», поиском
и тремя кнопками-счётчиками (они же фильтры по видам), список сообщений, внизу — выбранное сообщение целиком.

Сообщения хранит редактор: это его журнал. Писать в «Консоль» из кода редактора — как раньше:

```python
from ..core.log import log
log.warning("мало света")
```

Окно спрашивает их командой `console_lines` с выбранными видами и строкой поиска и получает **последние 300 подходящих**
(помнит редактор 3000). Старые не пропали: над списком строка «раньше — ещё N», найти их можно поиском или фильтром.
Так сделано потому, что прочитать тысячи строк нельзя, а рисовать их при каждом новом сообщении — долго.

| Что сделал человек | Команда |
|---|---|
| открыл окно, поменял фильтр или поиск; пришло новое сообщение | `console_lines` |
| выбрал сообщение | `console_text` — его полный текст |
| щёлкнул дважды | `console_open` — открыть «Файл.cs:строка» из текста |
| «Очистить», «Сложить» | `console_clear`, `console_collapse` |

Связки на Python: `app/console.py` (журнал → сообщения, счётчики, значки) и `app/remote_console.py` (команды).

### Окно внутри готовой панели

«Иерархия» и «Консоль» стоят на местах прежних панелей, а не новыми вкладками. Место держит `WindowPlace`
(`editor/pg_editor/app/window_place.py`): пока окна на C# не запустились, там подсказка, потом — само окно.
Какое окно в какую панель встаёт — `INSIDE` в `app/extension_windows.py`.

## Что осталось перенести

По порядку, каждая строка — отдельная работа со своим разделом в этом документе.

| Что | Объём сейчас (Python) | Замечание |
|---|---|---|
| «Свойства»: убрать старое окно | 2300 строк | **последним** (решение 15.12): пока всё остальное не перенесено, старое окно остаётся вкладкой рядом с новым |
| «Свойства»: уйти от виджетов Qt к показу картинкой | прослойка 1100 строк | нужны свои сложные поля на PG UI: выбор файла, цвет, кривые |
| Панели: проект, аниматор, графы, анимация и другие (13 штук) | 7500 строк | по одной |
| Сцена: окно сцены, инструменты, значки | 3100 строк | |
| Ядро редактора: документ, отмена, файлы, префабы, импорт | 10 400 строк | самая важная часть: на ней стоят все команды |
| Главное окно, меню, связь с движком | 5800 строк | |
| Свой хозяин окон на C# вместо Qt | — | после него Python не нужен совсем |

## Как проверять

| Что | Команда |
|---|---|
| Элементы и события PG UI | `dotnet test engine/tests/PG.Ui.Tests` |
| Окна редактора на C# | `dotnet test engine/tests/PG.Editor.Tests` |
| Лента Timeline в редакторе (снимок без окна на столе) | `PG_SHOT=/tmp/tl.png pytest editor/tests/test_timeline_like_unity.py -k csharp` |
| Окно в живом редакторе (без окна на столе) | тесты `editor/tests/test_inspector_widgets.py`, `test_inspector_new.py` — образец |

Пока редактор открыт, движок в репозитории не собирают: сборка и тесты идут в проверочной копии
(`~/.cache/pg-engine-check/work`; правило — в `CLAUDE.md`, «Нельзя без её „да“»).
