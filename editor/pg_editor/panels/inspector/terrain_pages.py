"""Страница «Рисование» у Terrain в «Свойствах», как Paint Terrain: что делает кисть, её форма и размер, палитра слоёв."""
from pathlib import Path

import numpy as np
from PyQt6.QtCore import QSize, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QIcon, QImage, QPainter, QPixmap
from PyQt6.QtWidgets import QButtonGroup, QComboBox, QFormLayout, QGridLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...core.land import terrain, terrain_layers
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.fields import EDITORS

# режим в списке -> кисть инструмента «terrain» (scene/tools/terrain.py)
MODES = {"raise_lower": "Raise", "paint": "Paint", "set_height": "SetHeight", "smooth": "Smooth"}
SIZE = Field("Radius", "float", 8.0, min=.5, max=100, slider=True)
OPACITY = Field("Strength", "float", .3, min=.01, max=2, slider=True)
HEIGHT = Field("Height", "float", 0.0, min=-1000, max=1000)
# что выбрано на странице: помнится, пока открыт редактор
STATE = {"mode": "raise_lower", "Shape": "Soft", "Radius": 8.0, "Strength": .3, "Height": 0.0, "Layer": 1}


def shape_icon(shape, size=36):
    """Картинка формы кисти: белое — сильно, чёрное — не трогает."""
    line = np.linspace(-1, 1, size)
    x, z = np.meshgrid(line, line)
    d2 = x * x + z * z
    force = np.clip(terrain.SHAPES[shape](d2, x * 4, z * 4, 4.0), 0, 1)
    gray = np.ascontiguousarray((force * 255).astype(np.uint8))
    return QIcon(QPixmap.fromImage(QImage(gray.tobytes(), size, size, size, QImage.Format.Format_Grayscale8).copy()))


def layer_icon(layer, project, size=52):
    """Слой в палитре: его картинка, а если нет — его цвет."""
    picture = QPixmap()
    if layer["Texture"] and project:
        picture.load(str(Path(project) / layer["Texture"]))
    if picture.isNull():
        picture = QPixmap(size, size)
        picture.fill(QColor(layer["Color"] or "#808080"))
    else:
        picture = picture.scaled(size, size, Qt.AspectRatioMode.KeepAspectRatioByExpanding, Qt.TransformationMode.SmoothTransformation)
        tint = QPainter(picture)
        tint.setCompositionMode(QPainter.CompositionMode.CompositionMode_Multiply)
        tint.fillRect(picture.rect(), QColor(layer["Color"] or "#ffffff"))
        tint.end()
    return QIcon(picture)


class PaintPage(QWidget):
    tool_changed = pyqtSignal(dict)             # значения инструмента «terrain»
    edited = pyqtSignal(str, object)            # поле компонента Terrain, значение
    replaced = pyqtSignal(dict)                 # все значения Terrain разом: слой добавили или убрали
    flatten_all = pyqtSignal(float)             # выровнять всю землю на эту высоту

    def __init__(self, context):
        super().__init__()
        self.context = context
        self.values = {}
        self.swatches = []
        self.layer_editors = {}
        self.labels = {}
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(8)
        self.mode = QComboBox()
        for key in MODES:
            call(self.mode.addItem, tr(f"terrain.mode.{key}"), key)
        self.mode.setCurrentIndex(list(MODES).index(STATE["mode"]))
        self.mode.activated.connect(lambda _i: self._set("mode", self.mode.currentData()))
        self.help = QLabel()
        self.help.setWordWrap(True)
        self.help.setObjectName("hint")
        column.addWidget(self.mode)
        column.addWidget(self.help)
        column.addWidget(self._shapes())
        column.addLayout(self._numbers())
        self.flatten = QPushButton()
        call(self.flatten.setText, tr("terrain.flatten_all"))
        self.flatten.clicked.connect(lambda: self.flatten_all.emit(STATE["Height"]))
        column.addWidget(self.flatten)
        self.palette = QWidget()
        self.grid = QGridLayout(self.palette)
        self.grid.setContentsMargins(0, 0, 0, 0)
        self.grid.setSpacing(4)
        self.layer_form = QFormLayout()
        column.addWidget(self.palette)
        column.addLayout(self._layer_buttons())
        column.addLayout(self.layer_form)
        column.addStretch(1)
        self._shown()

    def _layer_buttons(self):
        """Добавить слой и убрать выбранный, как Add Layer / Remove Layer."""
        row = QGridLayout()
        self.add_layer = QPushButton()
        self.remove_layer = QPushButton()
        call(self.add_layer.setText, tr("terrain.layer_add"))
        call(self.remove_layer.setText, tr("terrain.layer_remove"))
        self.add_layer.clicked.connect(lambda: self.replaced.emit(terrain_layers.added(self.values)))
        self.remove_layer.clicked.connect(self._remove)
        row.addWidget(self.add_layer, 0, 0)
        row.addWidget(self.remove_layer, 0, 1)
        return row

    def _remove(self):
        number = STATE["Layer"]
        STATE["Layer"] = max(1, number - 1)
        self.replaced.emit(terrain_layers.removed(self.values, number))

    def _numbers(self):
        """Размер, сила и высота кисти."""
        form = QFormLayout()
        self.rows = {}
        for field, key in ((SIZE, "terrain.size"), (OPACITY, "terrain.opacity"), (HEIGHT, "terrain.height")):
            editor = EDITORS[field.kind](field)
            editor.set_value(STATE[field.name])
            editor.edited.connect(lambda value, n=field.name: self._set(n, value))
            label = QLabel()
            call(label.setText, tr(key))
            form.addRow(label, editor)
            self.rows[field.name], self.labels[field.name] = editor, label
        return form

    def _shapes(self):
        row = QWidget()
        group = QButtonGroup(self)
        line = QGridLayout(row)
        line.setContentsMargins(0, 0, 0, 0)
        for n, shape in enumerate(terrain.SHAPES):
            button = QToolButton()
            button.setCheckable(True)
            button.setChecked(shape == STATE["Shape"])
            button.setIcon(shape_icon(shape))
            button.setIconSize(QSize(36, 36))
            call(button.setToolTip, tr(f"terrain.shape.{shape}"))
            button.clicked.connect(lambda _=False, s=shape: self._set("Shape", s))
            group.addButton(button)
            line.addWidget(button, 0, n)
        line.setColumnStretch(len(terrain.SHAPES), 1)
        return row

    def tool_values(self):
        return {"Brush": MODES[STATE["mode"]], **{k: STATE[k] for k in ("Shape", "Radius", "Strength", "Height", "Layer")}}

    def _set(self, key, value):
        STATE[key] = value
        self._shown()
        self.tool_changed.emit(self.tool_values())

    def _shown(self):
        mode = STATE["mode"]
        call(self.help.setText, tr(f"terrain.help.{mode}"))
        for widget in (self.rows["Height"], self.labels["Height"], self.flatten):
            widget.setVisible(mode == "set_height")
        self.palette.setVisible(mode == "paint")
        total = terrain_layers.count(self.values) if self.values else 0
        self.add_layer.setVisible(mode == "paint" and total < terrain.LAYERS)
        self.remove_layer.setVisible(mode == "paint" and total > 1)
        for name, editor in self.layer_editors.items():
            editor.setVisible(mode == "paint")
            self.labels[name].setVisible(mode == "paint")
        for n, swatch in enumerate(self.swatches, 1):
            swatch.setChecked(n == STATE["Layer"])
        if mode == "paint" and self.values:
            self._layer_fields()

    def show_values(self, values):
        """Значения компонента: слои в палитре и поля выбранного слоя."""
        self.values = values
        layers = terrain_layers.layers_of(values)
        project = getattr(self.context, "project", None)
        STATE["Layer"] = min(STATE["Layer"], len(layers))
        while len(self.swatches) > len(layers):         # слой убрали
            self.swatches.pop().deleteLater()
        while len(self.swatches) < len(layers):
            n = len(self.swatches) + 1
            swatch = QToolButton()
            swatch.setCheckable(True)
            swatch.setIconSize(QSize(52, 52))
            swatch.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextUnderIcon)
            swatch.setText(str(tr("terrain.layer", n)))
            swatch.clicked.connect(lambda _=False, n=n: self._set("Layer", n))
            self.grid.addWidget(swatch, (n - 1) // 4, (n - 1) % 4)
            self.swatches.append(swatch)
        for swatch, layer in zip(self.swatches, layers):
            swatch.setIcon(layer_icon(layer, project))
        self._shown()

    def _layer_fields(self):
        """Поля выбранного слоя: цвет, картинка, повтор, мягкость."""
        number = STATE["Layer"]
        names = [terrain_layers.field_name(number, part) for part in terrain_layers.PARTS]
        if list(self.layer_editors) != names:
            while self.layer_form.rowCount():
                self.layer_form.removeRow(0)
            self.layer_editors = {}
            fields = {f.name: f for f in schema.COMPONENTS["Terrain"]}
            for part, name in zip(terrain_layers.PARTS, names):
                editor = EDITORS[fields[name].kind](fields[name])
                editor.attach(self.context)
                editor.edited.connect(lambda value, n=name: self.edited.emit(n, value))
                label = QLabel()
                call(label.setText, tr(f"terrain.part.{part}"))
                self.layer_form.addRow(label, editor)
                self.layer_editors[name], self.labels[name] = editor, label
        for name, editor in self.layer_editors.items():
            editor.set_value(self.values.get(name, next(f.default for f in schema.COMPONENTS["Terrain"] if f.name == name)))
