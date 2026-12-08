# Как развивать редактор

**Проще всего — на C#:** свои окна, меню и кнопки, `EXTENSIONS.md`. Этот файл — если хочется менять сам редактор.

Редактор написан на Python и PyQt6. Он такой же твой, как движок. Здесь — с чего начать,
если ты знаешь C# и Unity.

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

Файл `editor/pg_editor/data/components.json`. Поле само появится в «Свойствах»:

```json
"Candle": {"Power": {"kind": "float", "default": 1, "min": 0, "max": 10}}
```

Свои компоненты игры сюда писать не надо: они берутся из твоего C#-кода.

## Где что лежит

| Хочу изменить… | Открой в `editor/pg_editor/` |
|---|---|
| меню и кнопки сверху | `app/menus.py` |
| список объектов слева | `panels/hierarchy/panel.py` |
| «Свойства» справа | `panels/inspector/panel.py` |
| поля: числа, цвет, файл | `widgets/fields.py` |
| стрелки в сцене | `scene/tools/handles.py` |
| окно «Игра» | `scene/game_view.py` |
| что происходит при перетаскивании файла | `app/assets.py` |
| иконки | `widgets/icons/*.svg` |

## Если сломалось

Редактор не запускается — запусти `./start.sh` в терминале. Последняя строка — сама ошибка,
над ней файл и номер строки. Как и в C#.
