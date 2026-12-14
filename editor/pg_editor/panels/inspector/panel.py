"""Свойства выделенного. Выделено несколько — правка меняет все сразу."""
from pathlib import Path
import time

from PyQt6.QtCore import QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QGuiApplication
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QLineEdit, QPushButton, QScrollArea, QToolButton, QVBoxLayout, QWidget

from ...core import component_ops as ops, schema, several
from ...core.document import replaced
from ...kit import call, tr
from ...widgets.component_icons import entity_icon
from ...widgets.icons import set_icon
from .add_component import AddComponentPopup
from . import heightmap_files
from .cards import CARDS
from .component_card import ComponentCard
from .missing_card import card_for
from .script_page import script_page
from .sources import SOURCES
from .layer_row import LayerRow
from .material_cards import MaterialCards
from .model_contents import ExtractMaterials, ModelContents, ModelMaterials
from .prefab_bar import PrefabBar
from .rig_card import RigSummary
from .sound_view import SoundView

MERGE_TIME = .8                 # секунд: правки одного поля подряд (колесо, перетаскивание) — одна отмена


class InspectorPanel(QScrollArea):
    code_wanted = pyqtSignal(str)
    script_wanted = pyqtSignal(str)     # открыть скрипт в редакторе кода
    layers_wanted = pyqtSignal()        # настроить слои и теги
    file_wanted = pyqtSignal(str)       # открыть настройки файла проекта
    tool_wanted = pyqtSignal(str, dict)  # взять инструмент сцены с этими значениями
    command_wanted = pyqtSignal(str, str)   # кнопка компонента: команда редактора и id объекта
    showing_changed = pyqtSignal()      # показывают другое: раздел, скрипт или звук (новые «Свойства» показывают то же)

    def __init__(self, doc):
        super().__init__()
        self.doc, self.section, self.ids, self.project = doc, "scene", [], None
        self.materials, self.material_folds = None, {}      # материалы выделенного объекта; какие свёрнуты
        self.point_at = None                # показать, на что указывает ссылка: (где искать, ключ)
        self.extensions = None              # расширения на C#: рисуют своё под полями компонента
        self.folded_headers = set()         # свёрнутые разделы компонентов
        self.locked = None                  # (раздел, [объекты]), если закрепили
        self.showing = ("section",)         # что показано: ("section",), ("script", путь), ("sound", путь, петля)
        self.signature, self.cards, self.folded, self.merge = None, [], set(), (None, 0.0, 0)
        self.setWidgetResizable(True)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        doc.selected.connect(lambda s: s == self.section and self.refresh())
        doc.changed.connect(lambda s, ids: s == self.section and not ids.isdisjoint(self.ids) and self.refresh())
        doc.changed.connect(lambda s, _ids: s in ("materials", "models", "shader") and self.materials and self.refresh())
        doc.loaded.connect(self.refresh)
        self.refresh()

    @property
    def item_id(self):
        return self.ids[-1] if self.ids else None

    @property
    def editors(self):
        return [pair for card in self.cards for pair in card.editors]

    @property
    def rows(self):
        return [(card.form, editor, editor.field, card.group.path) for card in self.cards for _path, editor in card.editors]

    def show_section(self, section):
        if self.locked:
            return
        self.section = section
        self.showing = ("section",)
        self.refresh()
        self.showing_changed.emit()

    # --- данные -> экран -----------------------------------------------------------
    def refresh(self):
        records = self.doc.data[self.section]
        self.ids = [i for i in (self.locked[1] if self.locked else self.doc.selection[self.section]) if i in records]
        items = [records[i] for i in self.ids]
        source = SOURCES[self.section]
        groups = list(source.groups(items)) if items else []
        header = bool(items) and source.entity_header
        signature = (self.section, tuple(self.ids), tuple((g.title, tuple((f.name, str(f.default), f.locked) for f in g.fields)) for g in groups))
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

    def _build(self, items, groups, header):
        self.cards, page = [], QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 12)
        column.setSpacing(0)
        if note := self._note():
            column.addWidget(note)
        if header:
            column.addLayout(self._header())
            self.layer_row, ids = LayerRow(self.project), list(self.ids)
            self.layer_row.edited.connect(lambda what, value: self._patch(ids, (what,), value))
            self.layer_row.settings_wanted.connect(self.layers_wanted)
            if not any(item["folder"] for item in items):
                column.addWidget(self.layer_row)
            self.prefab = PrefabBar(self.doc, self.item_id)
            column.addWidget(self.prefab)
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
            column.addWidget(self._add_button(), 0, Qt.AlignmentFlag.AlignHCenter)
        if self.section == "models" and self.ids and self.project:
            column.addWidget(ModelMaterials(self.doc, self.project, self.item_id))
            column.addWidget(ExtractMaterials(self.doc, self.project, self.item_id))
            column.addWidget(ModelContents(Path(self.project) / self.item_id, self.doc.data["models"][self.item_id]["Materials"], self.file_wanted.emit))
            column.addWidget(RigSummary(self.item_id))      # что движок нашёл в скелете сам — как сопоставление костей у Avatar
        column.addStretch()
        old = self.takeWidget()
        self.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()      # не сразу: сигнал мог прийти от виджета внутри неё

    def _add_button(self):
        add = QPushButton()
        add.setObjectName("addComponent")
        call(add.setText, tr("inspector.add_component"))
        add.clicked.connect(lambda: self._add_menu(add))
        return add

    def _note(self):
        """Строка сверху: ничего не выделено, выделено несколько или имя файла."""
        note = QLabel()
        note.setWordWrap(True)
        note.setContentsMargins(14, 12, 14, 8)
        note.setObjectName("hint")
        if not self.ids:
            call(note.setText, tr("inspector.empty"))
        elif len(self.ids) > 1:
            note.setObjectName("cardTitle")
            call(note.setText, tr("inspector.many", len(self.ids)))
        elif self.section in ("materials", "models", "data"):
            note.setText(self.item_id)
        else:
            return None
        return note

    def _header(self):
        row = QHBoxLayout()
        row.setContentsMargins(12, 10, 12, 10)
        row.setSpacing(8)
        picture = QLabel()
        picture.setPixmap(entity_icon(self.doc.data["scene"][self.item_id]).pixmap(QSize(28, 28)))
        row.addWidget(picture)
        self.active, self.name = QCheckBox(), QLineEdit()
        call(self.active.setToolTip, tr("inspector.active"))
        ids = list(self.ids)
        self.active.clicked.connect(lambda on: self._patch(ids, ("active",), on))
        self.name.editingFinished.connect(
            lambda box=self.name: box.isModified() and box.text().strip() and self._patch(ids, ("name",), box.text().strip()))
        row.addWidget(self.active)
        row.addWidget(self.name, 1)
        row.addWidget(self._lock())
        return row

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
        self.locked = (self.section, list(self.ids)) if on and self.ids else None
        self.signature = None
        self.refresh()
        self.showing_changed.emit()

    def _card(self, group):
        card, ids = card_for(group, CARDS.get(group.title, ComponentCard))(group, self, group.title in self.folded), list(self.ids)
        if hasattr(card, "tool_wanted"):            # карточка с инструментами сцены (Terrain)
            card.tool_wanted.connect(self.tool_wanted)
        card.edited.connect(lambda path, value: self._patch(ids, path, value))
        card.ready_set.connect(lambda path, values: self._apply_set(ids, path, values))
        card.action.connect(lambda what, name: self._component_action(ids, what, name))
        card.switched.connect(lambda name, on: ops.switch(self.doc, ids, name, on))
        card.code_wanted.connect(self.code_wanted)
        card.folded.connect(lambda name, on: (self.folded.add if on else self.folded.discard)(name))
        self.cards.append(card)
        if self.extensions and len(ids) == 1 and group.path[:1] == ("components",) and (view := self.extensions.inspector_view(group.title, ids[0])):
            card.body.layout().addWidget(view)
        return card

    # --- экран -> данные ------------------------------------------------------------
    def merge_key(self, what):
        """Одинаковый ключ у правок одного и того же, идущих подряд."""
        last, when, number = self.merge
        now = time.monotonic()
        if what != last or now - when > MERGE_TIME:
            number += 1
        self.merge = (what, now, number)
        return ("field", number)

    def _patch(self, ids, path, value):
        records = self.doc.data[self.section]
        ids = [i for i in ids if i in records]
        if not ids:
            return
        old, changes = several.at(records[ids[-1]], path), {}
        for i in ids:
            own = several.at(records[i], path)
            changes[i] = replaced(records[i], path, several.only_changed(old, value, own) if several.is_vector(own) and several.is_vector(old) and len(own) == len(old) == len(value) else several.plain(value))
        single = isinstance(value, list) and all(isinstance(v, dict) for v in value)       # список событий: каждая правка — своя отмена
        self.doc.edit(f"change {path[-1]}", self.section, changes, None if single else self.merge_key((tuple(ids), path)))

    def _apply_set(self, ids, path, values):
        records = self.doc.data[self.section]
        self.doc.edit("change", self.section, {i: replaced(records[i], path, {**several.at(records[i], path), **values}) for i in ids if i in records}, self.merge_key((tuple(ids), path, tuple(values))))

    def _add_menu(self, button):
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
        ops.add(self.doc, self.ids, name)

    def _component_action(self, ids, what, name):
        ids = [i for i in ids if i in self.doc.data["scene"]]
        clipboard = QGuiApplication.clipboard()
        if what in ("remove", "reset"):
            getattr(ops, what)(self.doc, ids, name)
        elif what in ("up", "down"):
            ops.move(self.doc, ids, name, -1 if what == "up" else 1)
        elif what == "copy":
            clipboard.setText(ops.to_text(self.doc.data["scene"][ids[-1]], name))
        elif what == "paste" and (values := ops.from_text(clipboard.text(), name)):
            ops.write(self.doc, ids, name, values)
        elif what.startswith("do:") and ids:
            self.command_wanted.emit(what[3:], ids[-1])
        elif what in heightmap_files.ACTIONS and ids:
            heightmap_files.ACTIONS[what](self, self.doc, ids)

