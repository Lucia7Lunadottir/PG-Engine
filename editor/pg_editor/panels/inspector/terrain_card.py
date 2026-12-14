"""Terrain в «Свойствах»: сверху инструменты (соседняя земля, рисование, лес, настройки), под ними — страница инструмента.
Кисть рисует в сцене инструмент «terrain» (scene/tools/terrain.py), лес — «trees». Здесь только выбор и их значения."""
import re

import numpy as np
from PyQt6.QtCore import QSize, pyqtSignal
from PyQt6.QtWidgets import QButtonGroup, QFormLayout, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...core import presets
from ...core.land import terrain
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.fields import EDITORS
from ...widgets.icons import set_icon
from .component_card import ComponentCard
from .terrain_pages import PaintPage

TABS = (("neighbor", "plus"), ("paint", "brush"), ("trees", "trees"), ("settings", "settings"))
LAYER_FIELD = re.compile(r"(Layer|Texture|Tiling|Softness)\d+$")      # они в палитре на странице «Рисование»
TREE_OPTIONS = {"Radius": 6.0, "Gap": 2.5, "Count": 5}
TREE_FIELDS = (Field("Radius", "float", 6.0, min=.5, max=100, slider=True), Field("Gap", "float", 2.5, min=.1, max=100), Field("Count", "int", 5, min=1, max=200))


class TerrainCard(ComponentCard):
    tool_wanted = pyqtSignal(str, dict)         # инструмент сцены и его значения
    tab = "paint"                               # открытая страница помнится между объектами

    def _field(self, field, context):
        if not LAYER_FIELD.match(field.name):
            super()._field(field, context)

    def _fields(self, context):
        self.context = context
        settings = self._settings_page(context)
        outer = QVBoxLayout()
        bar = QHBoxLayout()
        group = QButtonGroup(self)
        outer.setSpacing(10)
        self.pages = []
        self.tab_buttons = {}
        self.paint = PaintPage(context)
        self.paint.tool_changed.connect(lambda values: self.tool_wanted.emit("terrain", values))
        self.paint.edited.connect(lambda name, value: self.edited.emit((*self.group.path, name), value))
        self.paint.flatten_all.connect(self._flatten_all)
        self.paint.replaced.connect(lambda values: self.edited.emit(self.group.path, values))
        for name, icon in TABS:
            button = QToolButton()
            button.setCheckable(True)
            set_icon(button, icon)
            button.setIconSize(QSize(22, 22))
            call(button.setToolTip, tr(f"terrain.tab.{name}"))
            button.clicked.connect(lambda _=False, n=name: self.open_tab(n, use=True))
            group.addButton(button)
            bar.addWidget(button)
            self.tab_buttons[name] = button
        bar.addStretch(1)
        self.title = QLabel()
        self.title.setObjectName("fieldsTitle")
        outer.addLayout(bar)
        outer.addWidget(self.title)
        for page in (self._neighbor_page(), self.paint, self._trees_page(), settings):
            outer.addWidget(page)               # видна только открытая: спрятанные места не занимают
            self.pages.append(page)
        self.open_tab(TerrainCard.tab)
        return outer

    def _settings_page(self, context):
        """Обычные поля Terrain и карта высот, как Terrain Settings."""
        settings = QWidget()
        inside = QVBoxLayout()
        inside.setContentsMargins(0, 0, 0, 0)
        inside.addLayout(super()._fields(context))
        files = QHBoxLayout()
        for what in ("heightmap_import", "heightmap_export"):        # как Import Raw / Export Raw
            button = QPushButton()
            call(button.setText, tr(f"component.{what}"))
            button.clicked.connect(lambda _=False, w=what: self.action.emit(w, self.group.title))
            files.addWidget(button)
        inside.addLayout(files)
        settings.setLayout(inside)
        return settings

    def open_tab(self, name, use=False):
        """Открыть страницу; use — щёлкнули сами: взять и инструмент сцены."""
        TerrainCard.tab = name
        self.tab_buttons[name].setChecked(True)
        index = [n for n, _ in TABS].index(name)
        for n, page in enumerate(self.pages):
            page.setVisible(n == index)
        call(self.title.setText, tr(f"terrain.tab.{name}"))
        if not use:
            return
        if name == "neighbor":
            self.tool_wanted.emit("terrain", {"Brush": "Neighbor"})
        elif name == "paint":
            self.tool_wanted.emit("terrain", self.paint.tool_values())
        elif name == "trees":
            self.tool_wanted.emit("trees", dict(TREE_OPTIONS))

    def _help(self, key):
        label = QLabel()
        label.setWordWrap(True)
        label.setObjectName("hint")
        call(label.setText, tr(key))
        return label

    def _neighbor_page(self):
        page = QWidget()
        column = QVBoxLayout(page)
        column.setContentsMargins(0, 0, 0, 0)
        column.addWidget(self._help("terrain.help.neighbor"))
        column.addStretch(1)
        return page

    def _trees_page(self):
        page = QWidget()
        column = QVBoxLayout(page)
        form = QFormLayout()
        column.setContentsMargins(0, 0, 0, 0)
        column.addWidget(self._help("terrain.help.trees"))
        for field in TREE_FIELDS:
            editor = EDITORS[field.kind](field)
            editor.set_value(TREE_OPTIONS[field.name])
            editor.edited.connect(lambda value, n=field.name: self._tree_option(n, value))
            label = QLabel()
            call(label.setText, tr(f"option.{field.name}"))
            form.addRow(label, editor)
        column.addLayout(form)
        self.make_forest = QPushButton()
        call(self.make_forest.setText, tr("terrain.trees_create"))
        self.make_forest.clicked.connect(lambda: presets.create(self.context.doc, "trees"))
        column.addWidget(self.make_forest)
        column.addStretch(1)
        return page

    def _tree_option(self, name, value):
        TREE_OPTIONS[name] = value
        self.tool_wanted.emit("trees", dict(TREE_OPTIONS))

    def _flatten_all(self, height):
        """Вся земля на одной высоте: одна отмена, как Flatten Tile."""
        side = terrain.side_of(self.values)
        self.edited.emit((*self.group.path, "Heights"), terrain.encoded(np.full((side, side), height, "<f4")))

    def show_values(self, item):
        super().show_values(item)
        self.paint.show_values(self.values)
        scene = self.context.doc.data["scene"]
        self.make_forest.setVisible(not any("Trees" in e["components"] for e in scene.values()))
