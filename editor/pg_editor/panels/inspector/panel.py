"""«Свойства» (Inspector) выделенного, половина «данные → экран»: что выделено → какие карточки и поля показать.

Половина «экран → данные» (поле поменяли — записать) — inspector_edits.py. Выделено несколько — правка меняет все сразу.
Какие поля у раздела (объект сцены, материал, модель…) — sources.py; карточка компонента — component_card.py.
"""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QLineEdit, QScrollArea, QToolButton, QVBoxLayout, QWidget

from ...core import component_ops as ops, schema
from ...kit import call, tr
from ...widgets.component_icons import entity_icon
from ...widgets.icons import set_icon
from .add_component import AddComponentPopup
from .cards import CARDS
from .component_card import ComponentCard
from .inspector_edits import InspectorEdits
from .missing_card import card_for
from .script_page import script_page
from .sources import SOURCES
from .layer_row import LayerRow
from .material_cards import MaterialCards
from .page_parts import add_component_button, file_extras, page_note, scripts_note
from .prefab_bar import PrefabBar
from .sound_view import SoundView

class InspectorPanel(QScrollArea):
    """
    Окно «Свойства». QScrollArea — прокрутка: внутри одна страница (QWidget), её целиком строят заново,
    когда меняется ЧТО показано (другой объект, добавили компонент), и только обновляют значения, когда
    поменялись сами значения (тащат объект стрелкой).
    """
    code_wanted = pyqtSignal(str)
    script_wanted = pyqtSignal(str)     # открыть скрипт в редакторе кода
    layers_wanted = pyqtSignal()        # настроить слои и теги
    file_wanted = pyqtSignal(str)       # открыть настройки файла проекта
    tool_wanted = pyqtSignal(str, dict)  # взять инструмент сцены с этими значениями
    command_wanted = pyqtSignal(str, str)   # кнопка компонента: команда редактора и id объекта
    showing_changed = pyqtSignal()      # показывают другое: раздел, скрипт или звук (новые «Свойства» показывают то же)

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.section = "scene"              # какой раздел документа показан: scene, materials, models…
        self.ids = []                       # какие записи показаны (выделенные или закреплённые)
        self.project = None                 # папка проекта
        self.materials = None               # карточки материалов выделенного объекта (material_cards.py)
        self.material_folds = {}            # какие из них свёрнуты
        self.point_at = None                # показать, на что указывает ссылка: (где искать, ключ)
        self.extensions = None              # расширения на C#: рисуют своё под полями компонента
        self.folded_headers = set()         # свёрнутые разделы компонентов
        self.locked = None                  # (раздел, [объекты]), если закрепили
        self.showing = ("section",)         # что показано: ("section",), ("script", путь), ("sound", путь, петля)
        self.signature = None               # что сейчас построено; не поменялось — только обновить значения
        self.cards = []                     # карточки компонентов на странице
        self.folded = set()                 # свёрнутые карточки
        self.edits = InspectorEdits(self)   # «экран → данные»: inspector_edits.py
        self.setWidgetResizable(True)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        doc.selected.connect(lambda s: s == self.section and self.refresh())
        doc.changed.connect(lambda s, ids: s == self.section and not ids.isdisjoint(self.ids) and self.refresh())
        doc.changed.connect(lambda s, _ids: s in ("materials", "models", "shader") and self.materials and self.refresh())
        doc.loaded.connect(self.refresh)
        self.refresh()

    @property
    def item_id(self):
        """Последний выделенный: его значения показаны в полях (как в Unity при выделении нескольких)."""
        return self.ids[-1] if self.ids else None

    @property
    def editors(self):
        """Все поля на странице: [(путь, редактор)] — для тестов и пульта pgctl."""
        return [pair for card in self.cards for pair in card.editors]

    @property
    def rows(self):
        """Все строки формы: (форма, редактор, Field, путь карточки)."""
        return [(card.form, editor, editor.field, card.group.path) for card in self.cards for _path, editor in card.editors]

    def show_section(self, section):
        """Показать раздел документа (щёлкнули в «Иерархии» — scene, в «Проекте» по материалу — materials)."""
        if self.locked:
            return
        self.section = section
        self.showing = ("section",)
        self.refresh()
        self.showing_changed.emit()

    # --- данные -> экран -----------------------------------------------------------
    def refresh(self):
        """Привести «Свойства» к документу. Набор карточек и полей поменялся — построить страницу заново
        (_build), иначе только показать новые значения в готовых полях: так не мигает и не сбивает фокус."""
        records = self.doc.data[self.section]
        wanted = self.locked[1] if self.locked else self.doc.selection[self.section]
        self.ids = [i for i in wanted if i in records]
        items = [records[i] for i in self.ids]
        source = SOURCES[self.section]
        groups = list(source.groups(items)) if items else []
        header = bool(items) and source.entity_header
        signature = self._signature(groups)
        if signature != self.signature:
            self.signature = signature
            self._build(items, groups, header)
        for card in self.cards:
            card.show_values(items[-1])
            if len(items) > 1 and hasattr(card, "show_mixed"):
                card.show_mixed(items)
        if self.materials:
            self.materials.show_item(items[-1])
        if header:
            if not self.name.hasFocus() or self.name.text() != items[-1]["name"]:
                self.name.setText(items[-1]["name"])
            self.active.setChecked(items[-1]["active"])
            self.layer_row.show_item(items[-1])
            self.prefab.refresh()

    def _signature(self, groups):
        """Отпечаток того, ЧТО показано: раздел, записи и для каждой карточки — её поля."""
        cards = []
        for group in groups:
            fields = tuple((f.name, str(f.default), f.locked) for f in group.fields)
            cards.append((group.title, fields))
        return (self.section, tuple(self.ids), tuple(cards), schema.SCRIPTS["broken"])

    def _model_extras(self, column):
        """У модели: её материалы, что внутри и скелет (как сопоставление костей у Avatar); у картинки — превью."""
        for widget in file_extras(self.section, self.doc, self.project, self.item_id, self.file_wanted.emit):
            column.addWidget(widget)

    def _build(self, items, groups, header):
        """Построить страницу заново: подсказка, шапка объекта (галочка, имя, слой), карточки компонентов,
        материалы, кнопка «Добавить компонент». Старую страницу Qt удалит чуть позже (deleteLater)."""
        self.cards = []
        page = QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 12)
        column.setSpacing(0)
        note = page_note(self.ids, self.section)
        if note:
            column.addWidget(note)
        if stale := scripts_note(items):
            column.addWidget(stale)
        if header:
            self._build_header(column, items)
        elif self.ids:
            row = QHBoxLayout()
            row.addStretch()
            row.addWidget(self._lock())
            column.addLayout(row)
        for group in groups:
            column.addWidget(self._card(group))
        self.materials = MaterialCards(self) if header and len(items) == 1 else None
        if self.materials:
            column.addWidget(self.materials)
        if header and not any(item["folder"] for item in items):
            column.addSpacing(14)
            column.addWidget(add_component_button(self._add_menu), 0, Qt.AlignmentFlag.AlignHCenter)
        if self.section in ("models", "textures") and self.ids and self.project:
            self._model_extras(column)
        column.addStretch()
        self._replace_page(page)

    def _build_header(self, column, items):
        """Шапка объекта сцены: галочка и имя, строка «Слой / Теги», полоска префаба."""
        column.addLayout(self._header())
        self.layer_row = LayerRow(self.project)
        ids = list(self.ids)
        self.layer_row.edited.connect(lambda what, value: self.edits.patch(ids, (what,), value))
        self.layer_row.settings_wanted.connect(self.layers_wanted)
        if not any(item["folder"] for item in items):        # у папки нет слоя
            column.addWidget(self.layer_row)
        self.prefab = PrefabBar(self.doc, self.item_id)
        column.addWidget(self.prefab)

    def _replace_page(self, page):
        """Поставить новую страницу. Старую — спрятать и удалить не сразу: сигнал мог прийти от виджета внутри неё."""
        old = self.takeWidget()
        self.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()

    def _header(self):
        """Шапка объекта: значок, галочка «включён», имя, замок. Правки — через edits.patch, с Ctrl+Z."""
        row = QHBoxLayout()
        row.setContentsMargins(12, 10, 12, 10)
        row.setSpacing(8)
        picture = QLabel()
        picture.setPixmap(entity_icon(self.doc.data["scene"][self.item_id]).pixmap(QSize(28, 28)))
        row.addWidget(picture)
        self.active = QCheckBox()
        self.name = QLineEdit()
        call(self.active.setToolTip, tr("inspector.active"))
        ids = list(self.ids)
        self.active.clicked.connect(lambda on: self.edits.patch(ids, ("active",), on))
        self.name.editingFinished.connect(lambda: self._rename(ids))
        row.addWidget(self.active)
        row.addWidget(self.name, 1)
        row.addWidget(self._lock())
        return row

    def _rename(self, ids):
        """Имя дописали (Enter или ушли из поля). Пустое и нетронутое не записываем."""
        text = self.name.text().strip()
        if self.name.isModified() and text:
            self.edits.patch(ids, ("name",), text)

    def _lock(self):
        """Замок: «Свойства» не переключаются, что бы ни выделили."""
        button = QToolButton()
        button.setCheckable(True)
        button.setChecked(self.locked is not None)
        set_icon(button, "lock" if self.locked else "unlock")
        call(button.setToolTip, tr("inspector.lock"))
        button.clicked.connect(lambda on: QTimer.singleShot(0, lambda: self.lock(on)))
        return button

    def show_script(self, path):
        """Щёлкнули по скрипту в «Проекте»: показать код."""
        if self.locked:
            return
        self.ids, self.cards, self.signature = [], [], None
        self.setWidget(script_page(path, self.script_wanted.emit))
        self.showing = ("script", str(path))
        self.showing_changed.emit()

    def show_sound(self, path, loop):
        """Щёлкнули по звуку в «Проекте»: показать волну. None — «Свойства» закреплены."""
        if self.locked:
            return None
        view = SoundView(path, loop)
        self.ids, self.cards, self.signature = [], [], None
        self.setWidget(view)
        self.showing = ("sound", str(path), list(loop))
        self.showing_changed.emit()
        return view

    def lock(self, on):
        """Закрепить «Свойства» на том, что показано сейчас (замок), или отпустить."""
        self.locked = (self.section, list(self.ids)) if on and self.ids else None
        self.signature = None
        self.refresh()
        self.showing_changed.emit()

    def _card(self, group):
        """Карточка одного компонента. Свой класс карточки у Terrain и других — в cards.py (CARDS),
        у остальных ComponentCard. Её сигналы подключаются к правкам документа."""
        card_class = card_for(group, CARDS.get(group.title, ComponentCard))
        card = card_class(group, self, group.title in self.folded)
        ids = list(self.ids)
        if hasattr(card, "tool_wanted"):            # карточка с инструментами сцены (Terrain)
            card.tool_wanted.connect(self.tool_wanted)
        card.edited.connect(lambda path, value: self.edits.patch(ids, path, value))
        card.ready_set.connect(lambda path, values: self.edits.apply_set(ids, path, values))
        card.action.connect(lambda what, name: self.edits.component_action(ids, what, name))
        card.switched.connect(lambda name, on: ops.switch(self.doc, ids, name, on))
        card.code_wanted.connect(self.code_wanted)
        card.folded.connect(self._remember_fold)
        self.cards.append(card)
        self._add_extension_view(card, group, ids)
        return card

    def _remember_fold(self, name, on):
        """Карточку свернули или развернули: запомнить, чтобы после перестройки она была такой же."""
        if on:
            self.folded.add(name)
        else:
            self.folded.discard(name)

    def _add_extension_view(self, card, group, ids):
        """Расширение на C# (EXTENSIONS.md) рисует своё под полями компонента — только у одного выделенного."""
        if not self.extensions or len(ids) != 1 or group.path[:1] != ("components",):
            return
        view = self.extensions.inspector_view(group.title, ids[0])
        if view:
            card.body.layout().addWidget(view)

    def _add_menu(self, button):
        """Список компонентов под кнопкой «Добавить». Уже есть у всех выделенных — помечен, щелчок показывает его."""
        scene = self.doc.data["scene"]
        owned = [n for n in schema.COMPONENTS if all(n in scene[i]["components"] for i in self.ids)]
        popup = AddComponentPopup(self, [n for n in schema.COMPONENTS if n != "Transform"], owned)
        popup.chosen.connect(self.add_component)
        popup.present.connect(self.reveal)
        popup.move(button.mapToGlobal(button.rect().bottomLeft()))
        popup.show()

    def reveal(self, name):
        """Показать компонент, который уже есть."""
        card = next((c for c in self.cards if c.group.title == name), None)
        if card:
            card.fold(False)
            QTimer.singleShot(0, lambda: self.verticalScrollBar().setValue(card.y()))

    def add_component(self, name):
        """Добавить компонент всем выделенным (с тем, что ему нужно: component_needs.json)."""
        ops.add(self.doc, self.ids, name)
