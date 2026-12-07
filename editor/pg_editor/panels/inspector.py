"""Свойства выделенного. Откуда взять поля, решает источник (Source) своего раздела."""
from collections import namedtuple

from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import (QCheckBox, QFormLayout, QFrame, QHBoxLayout, QLabel, QLineEdit, QMenu,
                             QPushButton, QScrollArea, QToolButton, QVBoxLayout, QWidget)

from ..core import schema
from ..widgets.fields import EDITORS
from ..kit import call, tr
from .prefab_bar import PrefabBar

# title — заголовок; path — где лежат значения внутри записи; removable — имя компонента или None
Group = namedtuple("Group", "title path fields removable")


class Source:
    """Что показывать для одного раздела."""
    entity_header = False           # имя, галочка и кнопка «Добавить компонент»

    def groups(self, item):
        raise NotImplementedError


class SceneSource(Source):
    entity_header = True

    def groups(self, item):
        for name in item["components"]:
            fields = schema.COMPONENTS.get(name)
            if fields is not None:
                yield Group(name, ("components", name), fields, None if name == "Transform" else name)


class UiSource(Source):
    def groups(self, item):
        yield Group(item["type"], (), schema.UI_TYPES[item["type"]], None)


class GraphSource(Source):
    def __init__(self, section):
        self.section = section

    def groups(self, item):
        if item["type"] != "link":
            yield Group(item["type"], ("values",), schema.GRAPHS[self.section][item["type"]].fields, None)


class MaterialSource(Source):
    def groups(self, item):
        yield Group("Material", (), schema.MATERIAL, None)


class NoSource(Source):
    """У вкладки «Управление» всё на ней самой."""

    def groups(self, item):
        return ()


SOURCES = {"input": NoSource(), "materials": MaterialSource(), "scene": SceneSource(), "ui": UiSource(),
           "shader": GraphSource("shader"), "vfx": GraphSource("vfx")}


class InspectorPanel(QScrollArea):
    def __init__(self, doc):
        super().__init__()
        self.doc, self.section, self.item_id, self.project = doc, "scene", None, None
        self.signature, self.editors, self.rows = None, [], []
        self.setWidgetResizable(True)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        doc.selected.connect(lambda s: s == self.section and self.refresh())
        doc.changed.connect(lambda s, ids: s == self.section and self.item_id in ids and self.refresh())
        doc.loaded.connect(self.refresh)
        self.refresh()

    def show_section(self, section):
        self.section = section
        self.refresh()

    def refresh(self):
        chosen = self.doc.selection[self.section]
        items = self.doc.data[self.section]
        self.item_id = chosen[-1] if chosen and chosen[-1] in items else None
        item = items.get(self.item_id)
        groups = list(SOURCES[self.section].groups(item)) if item else []
        header = bool(item) and SOURCES[self.section].entity_header
        signature = (self.section, self.item_id, tuple((g.title, tuple(f.name for f in g.fields)) for g in groups))
        if signature != self.signature:
            self.signature = signature
            self._build(item, groups, header)
        for path, editor in self.editors:
            value = item
            for key in path:                    # поле могло появиться в коде позже, чем объект в сцене
                value = value.get(key, editor.field.default)
            editor.set_value(value)
        for form, row_editor, field, path in self.rows:
            values = item
            for key in path:
                values = values.get(key, {})
            form.setRowVisible(row_editor, schema.visible(field, values))
        if header:
            if not self.name.hasFocus() or self.name.text() != item["name"]:
                self.name.setText(item["name"])
            self.active.setChecked(item["active"])
            self.prefab.refresh()

    def _build(self, item, groups, header):
        self.editors, self.rows = [], []
        page = QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(14, 14, 14, 14)
        column.setSpacing(14)
        if item is not None and self.section == "materials":
            name = QLabel(self.item_id)
            name.setObjectName("hint")
            column.addWidget(name)
        if item is None:
            hint = QLabel()
            hint.setWordWrap(True)
            hint.setObjectName("hint")
            call(hint.setText, tr("inspector.empty"))
            column.addWidget(hint)
        if header:
            column.addLayout(self._header())
            self.prefab = PrefabBar(self.doc, self.item_id)
            column.addWidget(self.prefab)
        for group in groups:
            column.addWidget(self._group(group))
        if header and not item["folder"]:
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

    def _header(self):
        row = QHBoxLayout()
        self.active, self.name = QCheckBox(), QLineEdit()
        call(self.active.setToolTip, tr("inspector.active"))
        target = self.item_id
        self.active.clicked.connect(lambda on: self._patch(target, ["active"], on))
        self.name.editingFinished.connect(
            lambda box=self.name: box.text().strip() and self._patch(target, ["name"], box.text().strip()))
        row.addWidget(self.active)
        row.addWidget(self.name, 1)
        return row

    def _group(self, group):
        frame = QFrame()
        frame.setObjectName("card")
        box = QVBoxLayout(frame)
        box.setContentsMargins(14, 10, 14, 14)
        box.setSpacing(10)
        head = QHBoxLayout()
        title = QLabel(group.title)
        title.setObjectName("cardTitle")
        head.addWidget(title, 1)
        if group.removable:
            remove = QToolButton()
            remove.setText("✕")
            call(remove.setToolTip, tr("inspector.remove_component"))
            remove.clicked.connect(lambda: self._remove(group.removable))
            head.addWidget(remove)
        box.addLayout(head)
        if ready := schema.COMPONENT_PRESETS.get(group.title):
            box.addLayout(self._ready_sets(group, ready))
        form = QFormLayout()
        form.setVerticalSpacing(9)
        form.setHorizontalSpacing(12)
        form.setRowWrapPolicy(QFormLayout.RowWrapPolicy.WrapLongRows)
        form.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.AllNonFixedFieldsGrow)
        target = self.item_id
        for field in group.fields:
            if field.kind not in EDITORS:       # скрытые данные, например высоты ландшафта
                continue
            editor = EDITORS[field.kind](field)
            editor.attach(self)
            path = group.path + (field.name,)
            editor.edited.connect(lambda value, p=path: self._patch(target, list(p), value))
            form.addRow(field.name, editor)
            self.rows.append((form, editor, field, group.path))
            self.editors.append((path, editor))
        box.addLayout(form)
        return frame

    def _ready_sets(self, group, ready):
        """Кнопки готовых наборов значений: «День», «Закат»…"""
        row, target = QHBoxLayout(), self.item_id
        row.setSpacing(6)
        for name, values in ready.items():
            button = QPushButton()
            button.setObjectName("ready")
            call(button.setText, tr(f"ready.{name}"))
            button.clicked.connect(lambda _=False, v=values: self._patch(
                target, list(group.path), {**self._at(target, group.path), **v}))
            row.addWidget(button)
        return row

    def _at(self, item_id, path):
        value = self.doc.data[self.section][item_id]
        for key in path:
            value = value[key]
        return value

    def _patch(self, item_id, path, value):
        if item_id in self.doc.data[self.section]:
            self.doc.patch(f"change {path[-1]}", self.section, item_id, path, value)

    def _add_menu(self, button):
        menu = QMenu(self)
        have = self.doc.data["scene"][self.item_id]["components"]
        for name in schema.COMPONENTS:
            if name not in have:
                menu.addAction(name, lambda n=name: self.add_component(n))
        menu.exec(button.mapToGlobal(button.rect().bottomLeft()))

    def add_component(self, name):
        self._patch(self.item_id, ["components", name], schema.defaults(schema.COMPONENTS[name]))

    def _remove(self, name):
        item = self.doc.copy("scene", self.item_id)
        item["components"].pop(name, None)
        self.doc.edit("inspector.remove_component", "scene", {self.item_id: item})
