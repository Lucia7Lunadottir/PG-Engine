# PyQt для того, кто знает C# и UI Toolkit

> Незнакомое слово — в [Словаре](../start/WORDS.md). Уроки «добавь пункт меню, панель» — в `EDITOR.md`.
> Здесь — как вообще устроен PyQt, чтобы любой файл редактора читался, а не угадывался.

Редактор собран из Qt. **Qt** — большая библиотека окон на C++, **PyQt6** — она же, но для Python.
Имена классов и методов те же, что в C++, поэтому официальная документация Qt подходит целиком:
`https://doc.qt.io/qt-6/qwidget.html` — подставь имя класса в нижнем регистре.

Если ты писала окна на UI Toolkit, ты уже знаешь почти всё. Отличаются слова.


## Слова UI Toolkit → слова Qt

| UI Toolkit (Unity) | Qt | Что это |
|---|---|---|
| `VisualElement` | `QWidget` | любой кусок окна; всё остальное наследует его |
| `Label` | `QLabel` | надпись |
| `Button` | `QPushButton`, `QToolButton` | кнопка; `QToolButton` — маленькая, с иконкой |
| `TextField` | `QLineEdit` (одна строка), `QPlainTextEdit` (много) | поле ввода |
| `Toggle` | `QCheckBox` | галочка |
| `DropdownField` | `QComboBox` | выпадающий список |
| `Slider` | `QSlider` | ползунок |
| `ScrollView` | `QScrollArea` | прокрутка |
| `ListView` | `QListView`, `QListWidget` | список |
| `TreeView` | `QTreeView`, `QTreeWidget` | дерево (как «Иерархия») |
| `Foldout` | своя карточка компонента (`ComponentCard`) | сворачиваемый блок |
| `flex-direction: column` | `QVBoxLayout` | дети сверху вниз |
| `flex-direction: row` | `QHBoxLayout` | дети слева направо |
| — | `QFormLayout` | две колонки: подпись — поле (как в «Свойствах») |
| — | `QGridLayout` | таблица клеток |
| USS | QSS (`setStyleSheet`) | стили; у нас общий стиль ставит `kit.py`, свой — редко |
| `RegisterCallback<ClickEvent>(…)` | `button.clicked.connect(…)` | подписаться на событие |
| `event Action<T>` в своём классе | `имя = pyqtSignal(T)` | своё событие |
| `schedule.Execute(…).StartingIn(0)` | `QTimer.singleShot(0, …)` | сделать чуть позже, после текущего события |
| `generateVisualContent` | `paintEvent` + `QPainter` | рисовать самой (кривые, граф узлов) |
| `EditorWindow` | `QDockWidget` | окно-вкладка, которое можно таскать |
| `[MenuItem("…")]` | `QAction` в `QMenu` | пункт меню |
| `EditorUtility.DisplayDialog` | `QMessageBox` | окошко с вопросом |
| `EditorUtility.OpenFilePanel` | `QFileDialog` | выбор файла |
| `Process.Start` | `QProcess` | запустить другую программу |


## Как собирается окно

Как в UI Toolkit: окно — дерево элементов. Только вместо `Add(child)` детей кладут **в раскладку**
(layout), а раскладку — в виджет.

```python
page = QWidget()                     # пустой VisualElement
column = QVBoxLayout(page)           # раскладка «сверху вниз» сразу стала раскладкой page
column.addWidget(QLabel("Привет"))   # ребёнок 1
column.addWidget(QPushButton("Ок"))  # ребёнок 2
```

**Кто кого удаляет.** У каждого `QWidget` есть родитель. Удалили родителя — Qt удалит и детей.
Положила виджет в раскладку — его родителем стал виджет раскладки. Поэтому в коде редко
пишут `delete`: окна умирают вместе с родителем.


## Сигналы — это события C#

```python
class ExtractMaterials(QPushButton):
    done = pyqtSignal(str)                  # event Action<string> Done;

    def __init__(self):
        super().__init__()
        self.clicked.connect(self._extract) # Clicked += Extract;

    def _extract(self):
        self.done.emit("готово")            # Done?.Invoke("готово");
```

- Сигнал объявляют **на классе**, не в `__init__`: `done = pyqtSignal(str)`. В скобках — типы аргументов.
- `connect(функция)` — подписаться, `emit(…)` — вызвать всех подписчиков.
- Подписчиком может быть метод (`self._extract`) или `lambda` — короткая функция без имени.

### Ловушка: `lambda` в цикле

```python
for name in ["Ствол", "Хвоя"]:
    editor.edited.connect(lambda value, material=name: self._link(material, value))
```

Зачем `material=name`? Без него все лямбды увидят **последнее** значение `name` — «Хвоя»,
потому что в Python лямбда запоминает переменную, а не её значение. `material=name` копирует
значение в момент создания. В C# так же ведёт себя захват переменной `for` в старых версиях.


## События мыши и клавиш — это переопределённые методы

В UI Toolkit пишут `RegisterCallback<MouseDownEvent>`. В Qt — переопределяют метод с готовым именем:

| Событие | Метод |
|---|---|
| нажали мышь | `def mousePressEvent(self, event):` |
| двигают мышь | `def mouseMoveEvent(self, event):` |
| колесо | `def wheelEvent(self, event):` |
| клавиша | `def keyPressEvent(self, event):` |
| поменялся размер | `def resizeEvent(self, event):` |
| пора рисовать | `def paintEvent(self, event):` |

Внутри почти всегда последней строкой — `super().mousePressEvent(event)`: «а остальное — как обычно».
Без неё, например, перестанет работать выделение в списке.

**Фильтр событий** (`installEventFilter`) — подсмотреть события чужого виджета, не наследуя его.
Как `RegisterCallback` на чужой элемент.


## Списки и деревья: модель и вид

Простые списки — `QListWidget`/`QTreeWidget`: кладёшь строки руками, как в `ModelContents`
(«что внутри модели»). Большие — `QListView`/`QTreeView` плюс **модель**: класс, который отвечает
на вопросы «сколько строк», «что в строке 5». Это как `ListView.makeItem` + `bindItem`: вид спрашивает
только видимые строки, поэтому тысячи файлов в «Проекте» не тормозят.


## Таймеры и другие программы

- `QTimer.singleShot(0, f)` — вызвать `f` после того, как Qt закончит текущее событие. Нужен, когда
  виджет ещё не знает свой размер или когда правка внутри обработчика вызвала бы его же снова.
- `QTimer` с `timeout.connect` — повторять, как `InvokeRepeating`.
- `QProcess` — запустить программу. `startDetached` — запустить и забыть (так открывается Pony Creator
  двойным щелчком по `.pony`: `app/pony_watch.py`, `open`).


## Наши обёртки над Qt

| Где | Что | Зачем |
|---|---|---|
| `kit.tr("ключ")` | перевод строки | все надписи; ключи в `locales/ru.json`, `en.json` |
| `kit.call(title.setText, tr("ключ"))` | «вызвать и повторять при смене языка» | язык меняется без перезапуска |
| `qt.theme_color("accent")` | цвет из темы | никаких чисел цветов в коде |
| `widgets/fields.py`, `EDITORS` | поля «Свойств» по виду (`float`, `file`…) | одно поле — один класс |
| `doc.patch(…)`, `doc.edit(…)` | правка данных | только так работает Ctrl+Z |


## Ловушки, на которые уже наступали

| Что видно | Почему | Как правильно |
|---|---|---|
| `wrapped C/C++ object … has been deleted` | Qt удалил виджет (родителя закрыли), а Python всё ещё держит ссылку | проверять, жив ли, или отписываться при закрытии |
| программа падает при создании окна (`Aborted`) | `QApplication` никто не сохранил, Python его выбросил | `app = QApplication(…)` — в переменную, и держать |
| тест висит вечно | в коде открылся `QMessageBox` — он ждёт нажатия, а нажать некому | ошибки, которые не требуют решения, — в «Консоль» (`log.error`), а не окном |
| значение из лямбды «чужое» | лямбда в цикле без `имя=значение` | см. «Ловушка: lambda в цикле» |
| перестало выделяться/прокручиваться | переопределила событие и забыла `super()…Event(event)` | вызвать `super()` в конце |
| стили «не применяются» | общий QSS редактора важнее | цвета — через тему, не через `setStyleSheet` |


## Разбор настоящего файла

Класс `ModelMaterials` — «Материалы модели» в «Свойствах» модели: каждому материалу модели — свой файл `.pgmat`.

С 15.12.2026 «Свойства» целиком на C#, и этот класс теперь там: `engine/src/PG.Editor/Inspector/ModelMaterials.cs`.
Его прежний вид на PyQt оставлен здесь как пример — код ниже приведён полностью.

```python
class ModelMaterials(QWidget):                       # class ModelMaterials : VisualElement
    def __init__(self, doc, project, key):           # конструктор: документ, папка проекта, путь модели
        super().__init__()                           # : base() — без этого Qt-часть не создастся
        self.doc = doc                               # запомнить в полях объекта (this.doc = doc)
        self.project = project
        self.key = key
        self.rows = QFormLayout(self)                # раскладка «подпись — поле», сразу на этом виджете
        self.rows.setContentsMargins(0, 0, 0, 0)     # без отступов по краям: стоит внутри «Свойств»
        self.rows.addRow(self._title())              # строка-заголовок на всю ширину
        for name in self._parts_of_model():          # foreach (var name in PartsOfModel())
            self.rows.addRow(QLabel(name), self._slot(name))   # слева имя, справа поле файла
```

Конструктор только **собирает**: каждую часть делает своя функция с понятным именем.

```python
    def _parts_of_model(self):
        try:
            inside = glb.contents(Path(self.project) / self.key)   # что внутри .glb: core/assets/glb.py
        except (OSError, ValueError):                              # catch (IOException or FormatException)
            return []                                              # файл испорчен — слотов нет, окно живо
        return inside["materials"] + inside["bare"]                # «+» у списков — склеить (Concat)
```

Подчёркивание в начале имени (`_parts_of_model`) — «private»: снаружи класса не вызывать.
`Path(a) / b` — склеить путь, как `Path.Combine(a, b)`.

```python
    def _slot(self, name):
        field = Field(name, "file", "", options=("pgmat",))   # описание поля: имя, вид, по умолчанию, расширения
        editor = FileEditor(field)                            # то же поле файла, что в «Свойствах» компонентов
        editor.attach(self._context())                        # дать ему документ и папку (для ⊙ и картинок)
        links = self.doc.data["models"][self.key]["Materials"]
        editor.set_value(links.get(name, ""))                 # links.GetValueOrDefault(name, "")
        editor.edited.connect(lambda value, material=name: self._link(material, value))
        return editor
```

`edited` — сигнал поля: «выбрали другой файл». Лямбда с `material=name` — см. ловушку выше.

```python
    def _link(self, name, value):
        links = dict(self.doc.data["models"][self.key]["Materials"])   # КОПИЯ словаря: старый нужен Ctrl+Z
        if value:
            links[name] = value
        else:
            links.pop(name, None)                                       # links.Remove(name)
        self.doc.patch("model.remap", "models", self.key, ["Materials"], links)
```

Последняя строка — единственная, которая что-то меняет. Через `doc.patch`: название для отмены,
раздел документа, какая запись, путь к полю, новое значение. Дальше редактор сам сохранит настройки
модели и скажет движку перерисовать все объекты с этой моделью.

**Как проверено:** `editor/tests/test_assets.py`, `test_model_material_is_shared_by_all_its_objects` —
тест выбирает красный материал для ствола и смотрит на кадр движка, что ствол стал красным.


## Как искать ответ самой

1. Непонятный класс `QЧтоТо` — `https://doc.qt.io/qt-6/qчтото.html`. Примеры там на C++, но
   `obj->setText("a")` в Python — `obj.setText("a")`, а `nullptr` — `None`.
2. Наш класс или функция — вкладка **Editor API** на сайте документации (`python3 site/build.py`):
   страница на каждый файл редактора, на ней каждый класс и функция отдельно — что делает, от какого
   класса Qt сделан (ссылка на doc.qt.io), сигналы и **кто вызывает**. Описание пустое — значит, его ещё
   не написали в тройных кавычках; дописала — оно появится на сайте.
3. Не понимаешь, кто вызывает функцию, — там же «Вызывают», а если объект передают готовым (как `doc`) —
   поиск `.имя(` по папке: увидишь все вызовы и `connect(…)`.
4. Ошибка при запуске — последняя строка в терминале, над ней файл и номер строки (`start/ERRORS.md`).
