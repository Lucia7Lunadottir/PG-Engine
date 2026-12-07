"""Свойства выделенного. Выделено несколько — правка меняет все сразу."""
from collections import namedtuple
import time

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QLineEdit, QMenu, QPushButton, QScrollArea, QVBoxLayout, QWidget

from ..core import schema
from ..core.document import replaced
from ..kit import call, tr
from .component_card import ComponentCard
from .prefab_bar import PrefabBar

MERGE_TIME = .8                 # секунд: правки одного поля подряд (колесо, перетаскивание) — одна отмена

# title — заголовок; path — где лежат значения внутри записи; removable — имя компонента или None
Group = namedtuple("Group", "title path fields removable")


class Source:
    """Что показывать для одного раздела."""
    entity_header = False           # имя, галочка и кнопка «Добавить компонент»

    def groups(self, items):
        """Общие для всех записей группы полей."""
        raise NotImplementedError


class SceneSource(Source):
    entity_header = True

    def groups(self, items):
        for name in items[-1]["components"]:
            fields = schema.COMPONENTS.get(name)
            if fields is not None and all(name in item["components"] for item in items):
                yield Group(name, ("components", name), fields, None if name == "Transform" else name)


class UiSource(Source):
    def groups(self, items):
        if len({item["type"] for item in items}) == 1:
            yield Group(items[-1]["type"], (), schema.UI_TYPES[items[-1]["type"]], None)


class GraphSource(Source):
    def __init__(self, section):
        self.section = section

    def groups(self, items):
        kinds = {item["type"] for item in items}
        if len(kinds) == 1 and "link" not in kinds:
            kind = kinds.pop()
            yield Group(kind, ("values",), schema.GRAPHS[self.section][kind].fields, None)


class NoSource(Source):
    """У вкладки «Управление» всё на ней самой."""

    def groups(self, items):
        return ()


class MaterialSource(Source):
    def groups(self, items):
        yield Group("Material", (), schema.MATERIAL, None)


class ModelSource(Source):
    def groups(self, items):
        yield Group("Model", (), schema.MODEL, None)


SOURCES = {"models": ModelSource(), "input": NoSource(), "materials": MaterialSource(), "scene": SceneSource(), "ui": UiSource(),
           "shader": GraphSource("shader"), "vfx": GraphSource("vfx")}


class InspectorPanel(QScrollArea):
    code_wanted = pyqtSignal(str)

    def __init__(self, doc):
        super().__init__()
        self.doc, self.section, self.ids, self.project = doc, "scene", [], None
        self.signature, self.cards, self.folded, self.merge = None, [], set(), (None, 0.0, 0)
        self.setWidgetResizable(True)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        doc.selected.connect(lambda s: s == self.section and self.refresh())
        doc.changed.connect(lambda s, ids: s == self.section and not ids.isdisjoint(self.ids) and self.refresh())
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
        self.section = section
        self.refresh()

    # --- данные -> экран -----------------------------------------------------------
    def refresh(self):
        records = self.doc.data[self.section]
        self.ids = [i for i in self.doc.selection[self.section] if i in records]
        items = [records[i] for i in self.ids]
        source = SOURCES[self.section]
        groups = list(source.groups(items)) if items else []
        header = bool(items) and source.entity_header
        signature = (self.section, tuple(self.ids), tuple((g.title, tuple(f.name for f in g.fields)) for g in groups))
        if signature != self.signature:
            self.signature = signature
            self._build(items, groups, header)
        for card in self.cards:
            card.show_values(items[-1])
        if header:
            if not self.name.hasFocus() or self.name.text() != items[-1]["name"]:
                self.name.setText(items[-1]["name"])
            self.active.setChecked(items[-1]["active"])
            self.prefab.refresh()

    def _build(self, items, groups, header):
        self.cards, page = [], QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(14, 14, 14, 14)
        column.setSpacing(10)
        if note := self._note():
            column.addWidget(note)
        if header:
            column.addLayout(self._header())
            self.prefab = PrefabBar(self.doc, self.item_id)
            column.addWidget(self.prefab)
        for group in groups:
            column.addWidget(self._card(group))
        if header and not any(item["folder"] for item in items):
            add = QPushButton()
            call(add.setText, tr("inspector.add_component"))
            add.clicked.connect(lambda: self._add_menu(add))
            column.addWidget(add)
        column.addStretch()
        old = self.takeWidget()
        self.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()      # не сразу: сигнал мог прийти от виджета внутри неё

    def _note(self):
        """Строка сверху: ничего не выделено, выделено несколько или имя файла."""
        note = QLabel()
        note.setWordWrap(True)
        note.setObjectName("hint")
        if not self.ids:
            call(note.setText, tr("inspector.empty"))
        elif len(self.ids) > 1:
            note.setObjectName("cardTitle")
            call(note.setText, tr("inspector.many", len(self.ids)))
        elif self.section in ("materials", "models"):
            note.setText(self.item_id)
        else:
            return None
        return note

    def _header(self):
        row = QHBoxLayout()
        self.active, self.name = QCheckBox(), QLineEdit()
        call(self.active.setToolTip, tr("inspector.active"))
        ids = list(self.ids)
        self.active.clicked.connect(lambda on: self._patch(ids, ("active",), on))
        self.name.editingFinished.connect(
            lambda box=self.name: box.isModified() and box.text().strip() and self._patch(ids, ("name",), box.text().strip()))
        row.addWidget(self.active)
        row.addWidget(self.name, 1)
        return row

    def _card(self, group):
        card, ids = ComponentCard(group, self, group.title in self.folded), list(self.ids)
        card.edited.connect(lambda path, value: self._patch(ids, path, value))
        card.ready_set.connect(lambda path, values: self._apply_set(ids, path, values))
        card.removed.connect(lambda name: self._remove(ids, name))
        card.code_wanted.connect(self.code_wanted)
        card.folded.connect(lambda name, on: (self.folded.add if on else self.folded.discard)(name))
        self.cards.append(card)
        return card

    # --- экран -> данные ------------------------------------------------------------
    def _merge_key(self, what):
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
        old, changes = _at(records[ids[-1]], path), {}
        for i in ids:
            own = _at(records[i], path)
            changes[i] = replaced(records[i], path, _only_changed(old, value, own) if isinstance(own, list) else value)
        self.doc.edit(f"change {path[-1]}", self.section, changes, self._merge_key((tuple(ids), path)))

    def _apply_set(self, ids, path, values):
        records = self.doc.data[self.section]
        self.doc.edit("change", self.section, {i: replaced(records[i], path, {**_at(records[i], path), **values}) for i in ids if i in records})

    def _add_menu(self, button):
        menu, scene = QMenu(self), self.doc.data["scene"]
        for name in schema.COMPONENTS:
            if not all(name in scene[i]["components"] for i in self.ids):
                menu.addAction(name, lambda n=name: self.add_component(n))
        menu.exec(button.mapToGlobal(button.rect().bottomLeft()))

    def add_component(self, name):
        scene = self.doc.data["scene"]
        self.doc.edit("add component", "scene", {
            i: replaced(scene[i], ("components", name), schema.defaults(schema.COMPONENTS[name]))
            for i in self.ids if name not in scene[i]["components"]})

    def _remove(self, ids, name):
        scene = self.doc.data["scene"]
        self.doc.edit("inspector.remove_component", "scene", {
            i: {**scene[i], "components": {n: v for n, v in scene[i]["components"].items() if n != name}} for i in ids if i in scene})


def _at(record, path):
    for key in path:
        record = record.get(key) if isinstance(record, dict) else None
    return record


def _only_changed(old, new, own):
    """Изменили X у одного — у остальных тоже меняется только X, а Y и Z остаются своими."""
    return [n if n != o else mine for o, n, mine in zip(old, new, own)]
