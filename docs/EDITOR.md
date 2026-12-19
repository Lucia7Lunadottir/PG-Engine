# Как развивать редактор

**Проще всего — на C#:** свои окна, меню и кнопки, `EXTENSIONS.md`. Этот файл — если хочется менять сам редактор.

Редактор написан на Python и PyQt6. Он такой же твой, как движок. Здесь — с чего начать,
если ты знаешь C# и Unity. **Как устроен сам PyQt** (виджеты, сигналы, раскладки, ловушки, разбор
настоящего файла построчно) — «PyQt для того, кто знает C# и UI Toolkit» (`dev/PYQT.md`).

## Как увидеть свою правку

Сохрани файл → закрой редактор → запусти `./start.sh`. Собирать ничего не надо.

Перед коммитом: `./check.sh`. Он скажет, если что-то сломалось.

## Python глазами C#

| C# | Python |
|---|---|
| `{ }` | отступ в 4 пробела |
| `this.name` | `self.name` |
| `new Button()` | `QPushButton()` |
| конструктор `Foo()` | `def __init__(self):` |
| `null`, `true` | `None`, `True` |
| `x => x + 1` | `lambda x: x + 1` |
| `$"{name}!"` | `f"{name}!"` |
| `list.Where(x => x > 0)` | `[x for x in list if x > 0]` |
| `button.onClick.AddListener(Save)` | `button.clicked.connect(save)` |
| `event Action<string> Opened` | `opened = pyqtSignal(str)` |
| `Opened?.Invoke("a")` | `opened.emit("a")` |

## Самое главное правило

Данные сцены меняют **только** через `doc.edit` или `doc.patch`. Это как
`Undo.RecordObject` в Unity: иначе Ctrl+Z не узнает о правке.

```python
doc.patch("edit.name", "scene", item_id, ["components", "Light", "Intensity"], 2.0)
```

Слева направо: название для отмены, раздел, какой объект, путь к значению, новое значение.

## Урок 1. Новый объект в меню «Создать»

Файл `editor/pg_editor/core/presets.py`. Найди группу `"light"` и добавь строку:

```python
"candle": ("Candle", {"Light": {"Type": "Point", "Range": 4, "Color": "#ffb347"}}),
```

Название для меню — в `editor/pg_editor/locales/ru.json` и `en.json`:

```json
"preset.candle": "Свеча",
```

## Урок 2. Своя команда

Файл `editor/pg_editor/commands.py`. Команда «Поставить в ноль»:

```python
def _to_zero(doc, section, ids):
    changes = {}
    for i in ids:
        if "Transform" in doc.data[section][i]["components"]:
            item = doc.copy(section, i)
            item["components"]["Transform"]["Position"] = [0, 0, 0]
            changes[i] = item
    doc.edit("arrange.to_zero", section, changes)
```

И строка внутри списка `ARRANGE` (функция должна стоять выше него):

```python
Command("arrange.to_zero", _to_zero, SCENE, "Ctrl+0"),
```

Плюс `"arrange.to_zero": "Поставить в ноль"` в оба файла переводов. Команда появится
в меню «Расставить», с клавишей и с Ctrl+Z.

## Урок 3. Настройка компонента

Компоненты движка описаны на C#: struct с `[AddComponentMenu]`, поле само появится в «Свойствах»
после сборки движка. Если у компонента своя struct в движке — атрибуты прямо на ней; если движок читает его
по именам полей — описание в `engine/src/PG.Game/Components/<Имя>.cs`:

```csharp
[AddComponentMenu]
public struct Candle
{
    [Default(1f)]
    [Range(0f, 10f)]
    public float Power;
}
```

Все атрибуты с примерами — `engine/src/PG.Game/Core/InspectorAttributes.cs`.

Свои компоненты игры сюда писать не надо: они берутся из твоего C#-кода.

## Урок 4. Новая панель

Своя панель внутри редактора (как «Профайлер» или «Языки»). Для панели без Python есть `.pgpanel`
(«Свои панели редактора»); здесь — встроенная, в исходниках.

1. Папка `editor/pg_editor/panels/моя/`, в ней пустой `__init__.py` и `panel.py`:

```python
"""Окно «Моя»: что показывает, одной строкой."""
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ...kit import tr


class MyPanel(QWidget):
    def __init__(self, doc):
        super().__init__()
        self.doc, self.count = doc, QLabel()
        QVBoxLayout(self).addWidget(self.count)
        doc.changed.connect(lambda section, _ids: section == "scene" and self.refresh())     # сцену поправили — обновиться
        self.refresh()

    def refresh(self):
        self.count.setText(tr("my.count").format(len(self.doc.data["scene"])))
```

2. Поставить в окно: `app/window_parts.py`. В `_make_panels` создать: `window.my = MyPanel(window.doc)`.
   В список `DOCKS` добавить строку `("my", "my", BOTTOM)` (имя панели, поле окна, край), а в `TABBED` — `"my"`:
   тогда она встанет вкладкой рядом с «Проектом». `LEFT`, `RIGHT` — под «Иерархией» или под «Свойствами».
   Это только место при первом запуске: любую панель потом можно утащить за заголовок куда угодно.
   Отпущенная у правого края окна панель встаёт колонкой во всю высоту, у нижнего — строкой во всю ширину
   (`editor/pg_editor/app/dock_edges.py`: сам Qt ставит панель только рядом с той, что под мышью). Пока панель тащат
   у края, край подсвечен. Под Wayland Qt таскает панель как перетаскивание (drag-and-drop): окно узнаёт место по Drop.
   Сигналы панели подключить — в `app/window_wiring.py`, рядом с похожими.

3. Название и строки — в `locales/ru.json` и `en.json`: `"panel.my": "Моя"`, `"my.count": "Объектов: {}"`.
   В меню «Вид» панель появится сама.

4. Тест `editor/tests/test_my.py`: создать панель с документом, поправить документ, проверить текст.
   И `tests/test_architecture.py`: панели нельзя импортировать `app`, `scene`, `engine` — что нужно от движка,
   передаёт ей `app/` (как `self.profiler.use(self.play.session)`).

Правки данных из панели — только через `doc.edit(…)`, иначе не будет Ctrl+Z (страница «Редактор изнутри»).

## Где что лежит

| Хочу изменить… | Открой в `editor/pg_editor/` |
|---|---|
| меню и кнопки сверху | `app/menus.py` |
| список объектов слева | `panels/hierarchy/panel.py` |
| «Свойства» справа | окно на C# `engine/src/PG.Editor/Inspector/` (что показать); связка `app/inspector_link.py`, `app/inspector_edits.py` (поле поменяли — записать) |
| поля: числа, цвет, файл | `widgets/fields.py` |
| стрелки в сцене | `scene/tools/handles.py` |
| окно «Игра» | `scene/game_view.py` |
| что происходит при перетаскивании файла | `app/assets.py` |
| иконки | `widgets/icons/*.svg` |
| панели снизу и по бокам | `app/window_parts.py` (какие и где), `app/window_wiring.py` (что куда подключено); сами панели — `panels/*/panel.py` |
| окна середины: «Сцена», «Игра», «Интерфейс»… | тоже доки, как панели: `app/center_docks.py`. Код зовёт их `window.tabs`: `window.tabs.setCurrentWidget(страница)` — показать, `window.tabs.currentWidget()` — с каким работали последним |
| «Игра рядом со сценой», «развернуть панель» | `app/game_dock.py`, `app/maximize.py` |

## Если сломалось

Как искать и чинить баг по шагам — «Как искать и чинить баги» (`dev/engine/13-bugs.md`).

Редактор не запускается — запусти `./start.sh` в терминале. Последняя строка — сама ошибка,
над ней файл и номер строки. Как и в C#.
