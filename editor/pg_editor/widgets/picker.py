"""Окно поиска и выбора, как Select Object и Search: вкладки, типы, плитка или список."""
from pathlib import Path

from PyQt6.QtCore import QEvent, QFileInfo, QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QButtonGroup, QComboBox, QDialog, QHBoxLayout, QLabel, QLineEdit, QListWidget, QListWidgetItem, QSlider, QToolButton, QVBoxLayout

from ..core import search
from ..kit import call, tr
from .component_icons import entity_icon
from .icons import picture
from .thumbnails import Thumbnails

ITEM = Qt.ItemDataRole.UserRole
ICONS = {"model": "mesh", "material": "material", "texture": "image", "clip": "animation", "controller": "animation", "prefab": "prefab",
         "scene": "scene", "script": "script", "audio": "audio", "panel": "grid", "shader": "sparkle"}
SHOWN = 2000                        # больше глазами всё равно не пересмотреть


class ObjectPicker(QDialog):
    chosen = pyqtSignal(object)     # search.Found или None («ничего»)

    def __init__(self, parent, context, scopes=(search.SCENE, search.ASSET), allow=None, current="", empty=True):
        """context знает doc и project; allow(Found) — что вообще можно выбрать; empty — есть ли строка «Нет»."""
        super().__init__(parent)
        self.context = context
        self.allow = allow
        self.current = current
        self.empty = empty
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        call(self.setWindowTitle, tr("picker.title"))
        self.resize(620, 560)
        self.thumbnails = Thumbnails(self)
        self.thumbnails.ready.connect(self._thumbnail)
        self.everything = {scope: self._load(scope) for scope in scopes}
        self.scope = next((scope for scope in scopes if any(event.key == current for event in self.everything[scope])), scopes[0]) if current else scopes[0]
        self.search = QLineEdit()
        self.list = QListWidget()
        self.about = QLabel()
        self.search.installEventFilter(self)
        column = QVBoxLayout(self)
        column.addWidget(self.search)
        column.addLayout(self._bar(scopes))
        column.addWidget(self.list, 1)
        column.addWidget(self.about)
        self._setup()
        self._types()
        self.fill()
        self.search.setFocus()

    def _load(self, scope):
        if scope == search.ALL:
            return [found for one in (search.SCENE, search.COMMAND, search.ASSET) for found in self._load(one)]
        if scope == search.COMMAND:
            return self.context.command_items()
        project = self.context.project
        items = search.scene_items(self.context.doc) if scope == search.SCENE else search.asset_items(project) if project else ()
        return [item for item in items if self.allow is None or self.allow(item)]

    def _setup(self):
        self.search.setClearButtonEnabled(True)
        call(self.search.setPlaceholderText, tr("picker.hint"))
        self.search.textChanged.connect(lambda _t: self.fill())
        self.list.setUniformItemSizes(True)
        self.list.setWordWrap(True)
        self.list.setResizeMode(QListWidget.ResizeMode.Adjust)
        self.list.setMovement(QListWidget.Movement.Static)
        self.list.currentItemChanged.connect(lambda item, _old: self._explain(item))
        self.list.itemActivated.connect(self._choose)
        self.about.setObjectName("hint")
        self._resize(self.size.value())

    def _bar(self, scopes):
        row, self.tabs = QHBoxLayout(), QButtonGroup(self)
        for scope in scopes:
            button = QToolButton()
            call(button.setText, tr(f"picker.{scope}"))
            button.setCheckable(True)
            button.setChecked(scope == self.scope)
            button.clicked.connect(lambda _=False, scope=scope: self._switch(scope))
            self.tabs.addButton(button)
            button.setHidden(len(scopes) < 2)
            row.addWidget(button)
        self.kinds = QComboBox()
        self.size = QSlider(Qt.Orientation.Horizontal)
        self.kinds.activated.connect(lambda _i: self.fill())
        self.size.setRange(16, 96)
        self.size.setValue(22)
        self.size.setFixedWidth(100)
        self.size.valueChanged.connect(self._resize)
        row.addWidget(self.kinds)
        row.addStretch()
        row.addWidget(self.size)
        return row

    def _switch(self, scope):
        self.scope = scope
        self._types()
        self.fill()

    def _types(self):
        """Какие типы здесь вообще есть."""
        self.kinds.clear()
        self.kinds.addItem(str(tr("picker.any")), "")
        hidden = {suffix for suffixes in search.FILE_TYPES.values() for suffix in suffixes} - set(search.FILE_TYPES)
        for kind in sorted({type for found in self.everything[self.scope] for type in found.types} - hidden - {"Transform"}):
            self.kinds.addItem(str(tr(f"picker.type_{kind}")) if kind in search.FILE_TYPES else kind, kind)

    def _resize(self, size):
        """Мелко — список, крупно — плитка."""
        tiles = size > 40
        self.list.setViewMode(QListWidget.ViewMode.IconMode if tiles else QListWidget.ViewMode.ListMode)
        self.list.setIconSize(QSize(size, size))
        self.list.setGridSize(QSize(size + 40, size + 44) if tiles else QSize())

    # --- список ------------------------------------------------------------------------
    def fill(self):
        kind = self.kinds.currentData()
        items = self.everything[self.scope]
        if kind:
            items = [item for item in items if kind in item.types]
        self.list.clear()
        if self.empty and not self.search.text():
            self.list.addItem(QListWidgetItem(picture("error", "subtext"), str(tr("picker.none"))))
        for found in search.find(items, self.search.text())[:SHOWN]:
            row = QListWidgetItem(self._icon(found), found.name)
            row.setData(ITEM, found)
            self.list.addItem(row)
            if found.key == self.current:
                self.list.setCurrentItem(row)
        if not self.list.currentItem() and self.list.count():
            self.list.setCurrentRow(0)

    def _icon(self, found):
        if found.where == search.SCENE:
            return entity_icon(self.context.doc.data["scene"][found.key])
        if found.where == search.COMMAND:
            return picture("grid", "accent")
        file = QFileInfo(str(Path(self.context.project) / found.key.partition("#")[0]))
        return self.thumbnails.icon(file) or picture(ICONS.get(found.types[0], "file"))

    def _thumbnail(self, path):
        for index in range(self.list.count()):
            found = self.list.item(index).data(ITEM)
            if found and found.where == search.ASSET and str(Path(self.context.project) / found.key) == path:
                self.list.item(index).setIcon(self._icon(found))

    def _explain(self, item):
        found = item.data(ITEM) if item else None
        self.about.setText("" if not found else found.key if found.where == search.ASSET else f"{found.place}   {', '.join(found.types)}".strip())

    # --- выбор ------------------------------------------------------------------------------
    def eventFilter(self, watched, event):
        """Печатая, можно ходить стрелками и жать Enter."""
        if event.type() == QEvent.Type.KeyPress:
            if event.key() in (Qt.Key.Key_Up, Qt.Key.Key_Down, Qt.Key.Key_PageUp, Qt.Key.Key_PageDown):
                self.list.keyPressEvent(event)
                return True
            if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
                self._choose(self.list.currentItem())
                return True
        return super().eventFilter(watched, event)

    def _choose(self, item):
        if item:
            self.accept()
            self.chosen.emit(item.data(ITEM))
